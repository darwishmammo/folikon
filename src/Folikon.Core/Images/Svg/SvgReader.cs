using System.Runtime.CompilerServices;
using Folikon.Core.Documents;
using Folikon.Core.Drawing;

namespace Folikon.Core.Images.Svg;

/// <summary>
/// Turns an SVG file into drawing steps. It follows SVG 1.1 and the parts of SVG 2 that programs use. As in browsers,
/// mistakes in the file only affect the place where they are.
/// </summary>
internal sealed partial class SvgReader
{
    /// <summary>Elements inside each other in the file, and <see cref="DrawingStep.Depth"/> of the picture, which needs much more stack to write and to show.</summary>
    private const int MaxLevels = 1000, MaxDepth = 101;
    private const double MaxSize = 1_000_000;

    private static readonly string[] Effects = ["mask", "filter"], Markers = ["marker-start", "marker-mid", "marker-end", "marker"];

    private readonly SvgDocument _document;
    private readonly SvgLoading _loading;
    private readonly SvgBudget _budget;
    private readonly SvgStyles _styles;
    private readonly SvgGradients _gradients;

    // Everything that is being drawn at the moment, from the outside in. An element inside itself would never end.
    private readonly HashSet<SvgElement> _open = new(ReferenceEqualityComparer.Instance);
    private (double Width, double Height) _size;
    private double _rootFontSize = new SvgState().FontSize;

    private SvgReader(SvgDocument document, SvgLoading loading)
    {
        (_document, _loading, _budget) = (document, loading, loading.Budget);
        _styles = new(document.StyleSheets, loading);
        _gradients = new(document, _styles, _budget, ToPixels, ReportFeature);
    }

    private readonly record struct ViewBox(double X, double Y, double Width, double Height);

    /// <summary>The size of the picture in pixels, and how to draw it.</summary>
    public static (double Width, double Height, IReadOnlyList<DrawingStep> Steps) Read(SvgDocument document, SvgLoading loading)
    {
        var reader = new SvgReader(document, loading);
        reader._size = reader.FindSize();
        var steps = new List<DrawingStep>();
        reader.Draw(document.Root, new() { View = reader._size }, steps);
        if (DrawingStep.DepthOf(steps) > MaxDepth) throw new ImageException("The SVG picture has too many groups with opacity or clipping inside each other, which not all PDF readers can show. Save it with fewer groups, or as PNG.");
        return (reader._size.Width, reader._size.Height, steps);
    }

    private (double Width, double Height) FindSize()
    {
        var properties = _styles.PropertiesOf(_document.Root);
        var state = Inherit(new(), properties);
        _rootFontSize = state.FontSize;
        var viewBox = ReadViewBox(properties);
        // A percentage says how much of a website the picture fills, which has no meaning here.
        double? Fixed(string name) => Get(properties, name, state, 0) is { } value && SvgValues.Length(properties[name])!.Value.Unit is SvgUnit.None or SvgUnit.FontSize or SvgUnit.RootFontSize ? value : null;
        var (width, height) = (Fixed("width"), Fixed("height"));
        if (viewBox is { Width: > 0, Height: > 0 } box)
        {
            width ??= height is { } h ? h * box.Width / box.Height : box.Width;
            height ??= width * box.Height / box.Width;
        }
        if (width is not > 0 || height is not > 0)
            throw new ImageException("The SVG picture has no size. Add a width and a height above 0 to its first element, or a viewBox, for example <svg viewBox=\"0 0 800 600\" …>.");
        if (width > MaxSize || height > MaxSize) throw new ImageException("The SVG picture is larger than 1,000,000 pixels. Correct the width and height of its first element.");
        return (width.Value, height.Value);
    }

    /// <summary>Draws an element with everything in it.</summary>
    /// <param name="element">The element.</param>
    /// <param name="around">What it gets from the elements around it.</param>
    /// <param name="output">Receives the steps.</param>
    /// <param name="use">The properties of the "use" element that shows this one, or null.</param>
    private void Draw(SvgElement element, SvgState around, List<DrawingStep> output, Dictionary<string, string>? use = null)
    {
        if (!CanBeDrawn(element, isUsed: use is not null) || !IsForEverybody(element)) return;
        _budget.Add(new(Elements: 1));
        if (!Open(element)) return;
        try
        {
            var properties = _styles.PropertiesOf(element);
            if (properties.GetValueOrDefault("display")?.Trim() == "none") return;
            var state = Inherit(around, properties);
            state = state with { Matrix = ReadTransform(properties, state, isRoot: element.Parent is null).Then(state.Matrix) };
            if (!state.Matrix.IsUsable) return;

            foreach (var feature in Effects)
                if (properties.TryGetValue(feature, out var value) && value.Trim() != "none") ReportFeature(feature);
            if (properties.TryGetValue("mix-blend-mode", out var mode) && mode.Trim() != "normal") ReportFeature("mix-blend-mode");

            if (_isMeasuring)
            {
                DrawContent(element, properties, state, output, use);
                return;
            }
            var opacity = Math.Clamp(SvgValues.Fraction(ValueOf(element, properties, "opacity")) ?? 1, 0, 1);
            if (opacity == 0) return;
            var clip = ValueOf(element, properties, "clip-path");
            var content = opacity < 1 || clip is not null ? [] : output;
            DrawContent(element, properties, state, content, use);
            if (content == output) return;
            content = Clip(element, clip, state, content, () => BoundsOf(element, properties, state, use));
            if (opacity == 1) output.AddRange(content);
            else if (content.Count > 0) output.Add(Fade(content, opacity));
        }
        finally { _open.Remove(element); }
    }

    /// <summary>Begins with an element. Returns false if it is inside itself.</summary>
    private bool Open(SvgElement element)
    {
        if (_open.Count >= MaxLevels) throw TooDeep();
        CheckStack();
        return _open.Add(element);
    }

    /// <summary>Nobody can catch the error if a stack ends, so this has to come before it.</summary>
    private static void CheckStack()
    {
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack()) throw TooDeep();
    }

    private static ImageException TooDeep() => new("The SVG picture has too many elements inside each other. Save it with fewer groups, or as PNG.");

    private void DrawContent(SvgElement element, Dictionary<string, string> properties, SvgState state, List<DrawingStep> output, Dictionary<string, string>? use)
    {
        switch (element.Name)
        {
            case "g" or "a":
                foreach (var child in element.Children) Draw(child, state, output);
                break;
            case "svg" or "symbol":
                DrawView(element, properties, state, output, use);
                break;
            case "switch":
                // Programs put something that every reader understands at the end.
                if (element.Children.Find(c => CanBeDrawn(c, isUsed: false) && IsForEverybody(c)) is { } chosen) Draw(chosen, state, output);
                break;
            case "use":
                DrawUsed(properties, state, output);
                break;
            case "image":
                DrawImage(properties, state, output);
                break;
            case "text":
                DrawText(element, properties, state, output);
                break;
            default:
                if (element.Children.Find(c => IsAnimation(c.Name)) is { } animation) ReportFeature(animation.Name);
                DrawShape(element.Name, properties, state, output);
                break;
        }
    }

    /// <summary>Draws an area with its own units, such as an SVG picture inside another one.</summary>
    private void DrawView(SvgElement element, Dictionary<string, string> properties, SvgState state, List<DrawingStep> output, Dictionary<string, string>? use)
    {
        double x = 0, y = 0, width = _size.Width, height = _size.Height;
        var isRoot = element.Parent is null;
        if (!isRoot || use is not null)
        {
            (x, y) = (Get(properties, "x", state, state.View.Width) ?? 0, Get(properties, "y", state, state.View.Height) ?? 0);
            width = Size("width", state.View.Width);
            height = Size("height", state.View.Height);
            if (width <= 0 || height <= 0) return;
        }

        var viewBox = ReadViewBox(properties);
        if (viewBox is { Width: <= 0 } or { Height: <= 0 }) return;
        var inner = state with { Matrix = Matrix.Translate(x, y).Then(state.Matrix), View = (width, height) };
        if (viewBox is { } box) inner = inner with { Matrix = Fit(box, width, height, properties.GetValueOrDefault("preserveAspectRatio")).Then(inner.Matrix), View = (box.Width, box.Height) };

        if (isRoot && use is null)
        {
            if ((SvgValues.Color(properties.GetValueOrDefault("background-color")) ?? SvgValues.Color(properties.GetValueOrDefault("background"))) is { Opacity: > 0 } fill)
                output.Add(new DrawingStep.Fill(VectorPath.Rectangle(0, 0, width, height), new Paint.Solid(fill.Color, fill.Opacity), EvenOdd: false));
            // What is outside of the whole picture is cut off when it is placed on a page.
            foreach (var child in element.Children) Draw(child, inner, output);
            return;
        }
        var isCut = properties.GetValueOrDefault("overflow")?.Trim() is not ("visible" or "auto");
        var content = isCut ? [] : output;
        foreach (var child in element.Children) Draw(child, inner, content);
        if (isCut && content.Count > 0 && VectorPath.Rectangle(x, y, width, height).Transform(state.Matrix).Limit() is { } area) output.Add(new DrawingStep.Clip(area, EvenOdd: false, content));

        double Size(string name, double all) => (use is null ? null : Get(use, name, state, all)) ?? Get(properties, name, state, all) ?? all;
    }

    private void DrawUsed(Dictionary<string, string> properties, SvgState state, List<DrawingStep> output)
    {
        if (properties.GetValueOrDefault("href")?.Trim() is not { Length: > 0 } link) return;
        if (link[0] != '#')
        {
            ReportLink(link);
            return;
        }
        if (_document.Find(link[1..]) is not { } target) return;
        var (x, y) = (Get(properties, "x", state, state.View.Width) ?? 0, Get(properties, "y", state, state.View.Height) ?? 0);
        Draw(target, state with { Matrix = Matrix.Translate(x, y).Then(state.Matrix) }, output, properties);
    }

    private void DrawShape(string name, Dictionary<string, string> properties, SvgState state, List<DrawingStep> output)
    {
        if (CreatePath(name, properties, state) is not { IsEmpty: false } path) return;
        _budget.AddPoints(path.Points.Count);
        if (_isMeasuring)
        {
            Measure(path, state.Matrix);
            return;
        }
        foreach (var marker in Markers)
            if (properties.TryGetValue(marker, out var value) && value.Trim() != "none") ReportFeature("marker");
        if (!state.IsVisible) return;

        if (state.StrokesFirst) DrawStroke();
        // Readers draw a thin line for an area without any size, which nobody wants to see.
        if (path.WithoutLines() is { IsEmpty: false } area && PaintFor(state.Fill, state.FillOpacity, state, path.Bounds) is { } fill) AddFill(area, fill, state.IsEvenOdd);
        if (!state.StrokesFirst) DrawStroke();

        void DrawStroke()
        {
            if (state.Pen.Width <= 0 || PaintFor(state.Stroke, state.StrokeOpacity, state, path.Bounds) is not { } paint) return;
            var pen = state.Pen;
            // The file can say how long the path is, for example 100, so that dashes are percentages.
            if (pen.Dashes.Count > 0 && Get(properties, "pathLength", state, 0) is >= 0 and var length)
            {
                if (length == 0) pen = pen with { Dashes = [] };
                else
                {
                    var factor = path.Length() / length;
                    pen = pen with { Dashes = [.. pen.Dashes.Select(d => d * factor)], DashOffset = pen.DashOffset * factor };
                }
            }
            var dots = new VectorPath();
            var line = pen.Cap == LineCap.Butt ? path : path.SeparateDots(AddDot);
            var matrix = state.KeepsStrokeWidth ? Matrix.Identity : state.Matrix;
            if (!line.IsEmpty && (state.KeepsStrokeWidth ? line.Transform(state.Matrix) : line).MoveCloser(matrix) is var (close, moved)) output.Add(new DrawingStep.Stroke(close, paint, Limit(pen, moved.Scale, close), moved));
            if (!dots.IsEmpty) AddFill(dots, paint, isEvenOdd: false);

            void AddDot(Point at)
            {
                var radius = pen.Width / 2;
                var dot = pen.Cap == LineCap.Round ? VectorPath.Ellipse(at.X, at.Y, radius, radius) : VectorPath.Rectangle(at.X - radius, at.Y - radius, pen.Width, pen.Width);
                _budget.AddPoints(dot.Points.Count);
                dots.Append(dot);
            }
        }

        void AddFill(VectorPath shape, Paint paint, bool isEvenOdd)
        {
            if (shape.Transform(state.Matrix).Limit() is { } limited) output.Add(new DrawingStep.Fill(limited, paint, isEvenOdd));
        }
    }

    /// <summary>A pen with numbers that readers can handle. Millions of dashes would keep them busy for minutes.</summary>
    /// <param name="pen">What the file says.</param>
    /// <param name="scale">How much larger everything is on the page.</param>
    /// <param name="path">The line, or null for letters.</param>
    private Pen Limit(Pen pen, double scale, VectorPath? path = null)
    {
        const double most = VectorPath.Farthest, smallestDash = 0.05, mostRepetitions = 100_000, repetitionsPerPoint = 10;
        IReadOnlyList<double> dashes = [];
        if (pen.Dashes.Count > 0 && pen.Dashes.Sum(d => Math.Min(d, most)) is var sum && sum * scale >= smallestDash && (path?.Length() ?? 0) / sum is <= mostRepetitions and var repetitions)
        {
            _budget.AddPoints(pen.Dashes.Count + (long)(repetitions / repetitionsPerPoint));
            dashes = [.. pen.Dashes.Select(d => Math.Min(d, most))];
        }
        return pen with { Width = Math.Min(pen.Width, most), Dashes = dashes, DashOffset = VectorPath.Limit(pen.DashOffset, most) };
    }

    private VectorPath? CreatePath(string name, Dictionary<string, string> properties, SvgState state)
    {
        double X(string property) => Get(properties, property, state, state.View.Width) ?? 0;
        double Y(string property) => Get(properties, property, state, state.View.Height) ?? 0;
        switch (name)
        {
            case "path": return SvgPath.Read(properties.GetValueOrDefault("d"));
            case "polyline" or "polygon": return SvgPath.ReadPoints(properties.GetValueOrDefault("points"), isClosed: name == "polygon");
            case "line":
                var line = new VectorPath();
                line.MoveTo(new(X("x1"), Y("y1")));
                line.LineTo(new(X("x2"), Y("y2")));
                return line;
            case "circle":
                var r = Get(properties, "r", state, state.ViewDiagonal) ?? 0;
                return r > 0 ? VectorPath.Ellipse(X("cx"), Y("cy"), r, r) : null;
            case "ellipse":
                var (rx, ry) = Radii();
                return rx > 0 && ry > 0 ? VectorPath.Ellipse(X("cx"), Y("cy"), rx, ry) : null;
            case "rect":
                var (width, height) = (X("width"), Y("height"));
                if (width <= 0 || height <= 0) return null;
                (rx, ry) = Radii();
                return VectorPath.Rectangle(X("x"), Y("y"), width, height, Math.Min(rx, width / 2), Math.Min(ry, height / 2));
            default: return null;
        }

        // If only one is given, the other one is the same.
        (double, double) Radii()
        {
            double? rx = Get(properties, "rx", state, state.View.Width) is >= 0 and var a ? a : null, ry = Get(properties, "ry", state, state.View.Height) is >= 0 and var b ? b : null;
            return (rx ?? ry ?? 0, ry ?? rx ?? 0);
        }
    }

    /// <summary>What to draw with, or null for nothing.</summary>
    /// <param name="paint">What the file says.</param>
    /// <param name="opacity">How opaque it is.</param>
    /// <param name="state">The units of the shape.</param>
    /// <param name="bounds">Finds the rectangle around the shape, or null for text, whose size is not known yet.</param>
    private Paint? PaintFor(SvgPaint? paint, double opacity, SvgState state, Func<Area?>? bounds)
    {
        if (opacity <= 0) return null;
        switch (paint?.Kind)
        {
            case SvgPaintKind.Color when paint.Opacity > 0: return new Paint.Solid(paint.Color, paint.Opacity * opacity);
            case SvgPaintKind.CurrentColor when state.ColorOpacity > 0: return new Paint.Solid(state.Color, state.ColorOpacity * opacity);
            case SvgPaintKind.Reference:
                var server = _document.Find(paint.Id!);
                if (server?.Name is "linearGradient" or "radialGradient" && _gradients.Create(server, state, bounds?.Invoke(), isForText: bounds is null) is { } gradient) return opacity < 1 ? gradient.Fade(opacity) : gradient;
                if (server?.Name == "pattern") ReportFeature("pattern");
                return PaintFor(paint.Fallback, opacity, state, bounds);
            default: return null;
        }
    }

    private static DrawingStep Fade(List<DrawingStep> content, double opacity) => content switch
    {
        // One shape alone does not need a group.
        [DrawingStep.Fill fill] => fill with { Paint = fill.Paint.Fade(opacity) },
        [DrawingStep.Stroke stroke] => stroke with { Paint = stroke.Paint.Fade(opacity) },
        [DrawingStep.Image image] => image with { Opacity = image.Opacity * opacity },
        _ => new DrawingStep.Group(content, opacity),
    };

    private SvgState Inherit(SvgState around, Dictionary<string, string> properties)
    {
        var state = around with { KeepsStrokeWidth = false };
        // First of all, because lengths can depend on it.
        if (properties.TryGetValue("font-size", out var size) && ReadFontSize(size, around) is >= 0 and var fontSize) state = state with { FontSize = fontSize };
        foreach (var (name, value) in properties)
        {
            state = name switch
            {
                "color" => SvgValues.Color(value) is var (color, opacity) ? state with { Color = color, ColorOpacity = opacity } : state,
                "fill" => SvgPaint.Read(value) is { } fill ? state with { Fill = fill } : state,
                "stroke" => SvgPaint.Read(value) is { } stroke ? state with { Stroke = stroke } : state,
                "fill-opacity" => SvgValues.Fraction(value) is { } opacity ? state with { FillOpacity = Math.Clamp(opacity, 0, 1) } : state,
                "stroke-opacity" => SvgValues.Fraction(value) is { } opacity ? state with { StrokeOpacity = Math.Clamp(opacity, 0, 1) } : state,
                "fill-rule" => value.Trim() switch { "evenodd" => state with { IsEvenOdd = true }, "nonzero" => state with { IsEvenOdd = false }, _ => state },
                "clip-rule" => value.Trim() switch { "evenodd" => state with { IsClipEvenOdd = true }, "nonzero" => state with { IsClipEvenOdd = false }, _ => state },
                "stroke-width" => SvgValues.Length(value) is { Value: >= 0 } width ? state with { Pen = state.Pen with { Width = ToPixels(width, state, state.ViewDiagonal) } } : state,
                "stroke-linecap" => value.Trim() switch
                {
                    "butt" => state with { Pen = state.Pen with { Cap = LineCap.Butt } },
                    "round" => state with { Pen = state.Pen with { Cap = LineCap.Round } },
                    "square" => state with { Pen = state.Pen with { Cap = LineCap.Square } },
                    _ => state,
                },
                "stroke-linejoin" => value.Trim() switch
                {
                    "miter" or "miter-clip" or "arcs" => state with { Pen = state.Pen with { Join = LineJoin.Miter } },
                    "round" => state with { Pen = state.Pen with { Join = LineJoin.Round } },
                    "bevel" => state with { Pen = state.Pen with { Join = LineJoin.Bevel } },
                    _ => state,
                },
                "stroke-miterlimit" => SvgValues.Number(value) is >= 1 and var limit ? state with { Pen = state.Pen with { MiterLimit = limit } } : state,
                "stroke-dasharray" => state with { Pen = state.Pen with { Dashes = ReadDashes(value, state) ?? state.Pen.Dashes } },
                "stroke-dashoffset" => SvgValues.Length(value) is { } offset ? state with { Pen = state.Pen with { DashOffset = ToPixels(offset, state, state.ViewDiagonal) } } : state,
                "vector-effect" => state with { KeepsStrokeWidth = value.Trim() == "non-scaling-stroke" },
                "paint-order" => state with { StrokesFirst = value.TrimStart().StartsWith("stroke", StringComparison.Ordinal) },
                "font-family" => state with { FontName = value.Split(',')[0].Trim().Trim('"', '\'').Trim() },
                "font-weight" => state with { FontWeight = ReadFontWeight(value.Trim(), around.FontWeight) },
                "font-style" => value.Trim() switch { "italic" or "oblique" => state with { IsItalic = true }, "normal" => state with { IsItalic = false }, _ => state },
                "letter-spacing" => value.Trim() == "normal" ? state with { LetterSpacing = 0 } : SvgValues.Length(value) is { } spacing ? state with { LetterSpacing = ToPixels(spacing, state, state.View.Width) } : state,
                "word-spacing" => value.Trim() == "normal" ? state with { WordSpacing = 0 } : SvgValues.Length(value) is { } spacing ? state with { WordSpacing = ToPixels(spacing, state, state.View.Width) } : state,
                "text-anchor" => value.Trim() switch { "start" => state with { Anchor = TextAnchor.Start }, "middle" => state with { Anchor = TextAnchor.Middle }, "end" => state with { Anchor = TextAnchor.End }, _ => state },
                "dominant-baseline" => ReadBaseline(value) is { } baseline ? state with { Baseline = baseline } : state,
                "baseline-shift" => state with { BaselineShift = around.BaselineShift + ReadShift(value.Trim(), state, around) },
                "xml:space" => state with { KeepsSpaces = value.Trim() == "preserve" },
                "white-space" => state with { KeepsSpaces = value.Trim() is "pre" or "pre-wrap" or "break-spaces" },
                "writing-mode" => state with { IsVertical = value.Trim() is "tb" or "tb-rl" or "vertical-rl" or "vertical-lr" },
                "visibility" => value.Trim() switch { "visible" => state with { IsVisible = true }, "hidden" or "collapse" => state with { IsVisible = false }, _ => state },
                _ => state,
            };
        }
        return state;
    }

    private static double ReadFontWeight(string value, double around) => value switch
    {
        "normal" => 400,
        "bold" => 700,
        "bolder" => around < 350 ? 400 : around < 550 ? 700 : 900,
        "lighter" => around < 550 ? 100 : around < 750 ? 400 : 700,
        _ => SvgValues.Number(value) is >= 1 and <= 1000 and var weight ? weight : around,
    };

    /// <summary>How far letters move up, such as the 2 of a square metre. The usual fonts do it like this.</summary>
    private double ReadShift(string value, SvgState state, SvgState around) => value switch
    {
        "super" => 0.4 * around.FontSize,
        "sub" => -0.2 * around.FontSize,
        _ => SvgValues.Length(value) is { } length ? ToPixels(length, state, around.FontSize) : 0,
    };

    private double? ReadFontSize(string value, SvgState around)
    {
        const double step = 1.2;
        var usual = new SvgState().FontSize;
        return value.Trim() switch
        {
            "xx-small" => usual / step / step / step,
            "x-small" => usual / step / step,
            "small" => usual / step,
            "medium" => usual,
            "large" => usual * step,
            "x-large" => usual * step * step,
            "xx-large" => usual * step * step * step,
            "smaller" => around.FontSize / step,
            "larger" => around.FontSize * step,
            _ => SvgValues.Length(value) is { } length ? ToPixels(length, around, around.FontSize) : null,
        };
    }

    /// <summary>The lengths of lines and gaps, or null if the value is wrong. An empty list means a line without gaps.</summary>
    private List<double>? ReadDashes(string value, SvgState state)
    {
        if (value.Trim() == "none") return [];
        if (SvgValues.Lengths(value) is not { } lengths) return null;
        _budget.AddPoints(lengths.Count);
        var dashes = lengths.ConvertAll(l => ToPixels(l, state, state.ViewDiagonal));
        if (dashes.Exists(d => d < 0)) return null;
        if (dashes.Sum() is 0 or double.PositiveInfinity) return [];
        return dashes.Count % 2 == 0 ? dashes : [.. dashes, .. dashes];
    }

    private Matrix ReadTransform(Dictionary<string, string> properties, SvgState state, bool isRoot)
    {
        if (!properties.TryGetValue("transform", out var text) || SvgValues.Transform(text) is not { } matrix || matrix == Matrix.Identity) return Matrix.Identity;
        // The whole picture turns around its middle, like everything on a website. Elements in it turn around the point 0, 0.
        if (SvgValues.Place(properties.GetValueOrDefault("transform-origin") ?? (isRoot ? "center" : null)) is not var (placeX, placeY)) return matrix;
        var (x, y) = (ToPixels(placeX, state, state.View.Width), ToPixels(placeY, state, state.View.Height));
        return Matrix.Translate(-x, -y).Then(matrix).Then(Matrix.Translate(x, y));
    }

    private static ViewBox? ReadViewBox(Dictionary<string, string> properties) =>
        properties.TryGetValue("viewBox", out var text) && SvgValues.Numbers(text) is [var x, var y, var width, var height] ? new(x, y, width, height) : null;

    /// <summary>Places a view box in an area. Usually it keeps its proportions and is in the middle.</summary>
    private static Matrix Fit(ViewBox box, double width, double height, string? how)
    {
        var (scaleX, scaleY) = (width / box.Width, height / box.Height);
        var words = (how ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var align = words.FirstOrDefault(w => w != "defer") ?? "";
        if (align == "none") return Matrix.Translate(-box.X, -box.Y).Then(Matrix.Scaling(scaleX, scaleY));
        var scale = words.Contains("slice") ? Math.Max(scaleX, scaleY) : Math.Min(scaleX, scaleY);
        return Matrix.Translate(-box.X, -box.Y).Then(Matrix.Scaling(scale, scale))
            .Then(Matrix.Translate(Part("xMin", "xMax") * (width - scale * box.Width), Part("YMin", "YMax") * (height - scale * box.Height)));

        double Part(string first, string last) => align.Contains(first, StringComparison.Ordinal) ? 0 : align.Contains(last, StringComparison.Ordinal) ? 1 : 0.5;
    }

    /// <summary>The value of a property that elements do not get from those around them, unless they say so.</summary>
    private string? ValueOf(SvgElement element, Dictionary<string, string> properties, string name)
    {
        var value = properties.GetValueOrDefault(name);
        while (value?.Trim() == "inherit")
        {
            if (element.Parent is not { } parent) return null;
            element = parent;
            value = _styles.PropertiesOf(element).GetValueOrDefault(name);
        }
        return value;
    }

    /// <summary>A length in pixels, or null if it is missing or wrong.</summary>
    private double? Get(Dictionary<string, string> properties, string name, SvgState state, double all) =>
        properties.TryGetValue(name, out var text) && SvgValues.Length(text) is { } length ? ToPixels(length, state, all) : null;

    private double ToPixels(SvgLength length, SvgState state, double all) => length.Value * length.Unit switch
    {
        SvgUnit.Percent => all / 100,
        SvgUnit.FontSize => state.FontSize,
        SvgUnit.RootFontSize => _rootFontSize,
        SvgUnit.ViewWidth => _size.Width,
        SvgUnit.ViewHeight => _size.Height,
        SvgUnit.ViewSmaller => Math.Min(_size.Width, _size.Height),
        SvgUnit.ViewLarger => Math.Max(_size.Width, _size.Height),
        _ => 1,
    };

    private bool CanBeDrawn(SvgElement element, bool isUsed)
    {
        switch (element.Name)
        {
            case "svg" or "g" or "a" or "use" or "switch" or "path" or "rect" or "circle" or "ellipse" or "line" or "polyline" or "polygon" or "text" or "image": return true;
            case "symbol": return isUsed;
            // Usually it is in a "switch" with a text for programs that cannot show websites.
            case "foreignObject" when element.Parent?.Name == "switch": return false;
            case "foreignObject" or "script":
                ReportFeature(element.Name);
                return false;
            default:
                if (IsAnimation(element.Name)) ReportFeature(element.Name);
                return false;
        }
    }

    private static bool IsAnimation(string name) => name is "animate" or "animateMotion" or "animateTransform" or "animateColor" or "set";

    /// <summary>
    /// False for parts that need a certain program, and for texts in other languages than English, which is what a browser
    /// with the usual settings shows.
    /// </summary>
    private bool IsForEverybody(SvgElement element)
    {
        if (!string.IsNullOrWhiteSpace(element.Attribute("requiredExtensions"))) return false;
        if (element.Attribute("systemLanguage") is not { } languages) return true;
        _budget.AddRead(languages.Length);
        foreach (var range in languages.AsSpan().Split(','))
        {
            var language = languages.AsSpan(range).Trim();
            if (language.StartsWith("en", StringComparison.OrdinalIgnoreCase) && (language.Length == 2 || language[2] == '-')) return true;
        }
        return false;
    }

    private void ReportFeature(string name) =>
        _loading.Reports.Once("FOL010", name, () => $"The SVG picture uses '{name}', which Folikon does not draw. The rest is there. If something is missing, save the picture without it, or as PNG.");

    private void ReportLink(string link) =>
        _loading.Reports.Once("FOL010", "link", () => $"The SVG picture refers to '{Objects.PdfString.Shorten(link, 100)}'. Folikon never opens other files or websites, so this part is missing. Save the picture with everything inside it.");
}
