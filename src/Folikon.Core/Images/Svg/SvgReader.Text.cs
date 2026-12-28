using System.Text;
using Folikon.Core.Drawing;

namespace Folikon.Core.Images.Svg;

/// <summary>
/// The part of the reader for text. It finds out which letters there are and what the file says about their places. The
/// rest happens when the picture is drawn, because only then the font is known.
/// </summary>
internal sealed partial class SvgReader
{
    /// <summary>Placing a letter is as much work as drawing several points.</summary>
    private const int PointsPerLetter = 4;

    private static readonly BuiltInPictureFonts MeasuringFonts = new();
    private static readonly List<double> NoValues = [];

    /// <summary>One character with the style it has.</summary>
    private readonly record struct Letter(char Character, int Style, bool KeepsSpaces);

    /// <summary>What an element says about its letters.</summary>
    /// <param name="Start">Its first letter.</param>
    /// <param name="End">The letter after its last one.</param>
    private sealed record Instructions(int Start, int End, List<double> X, List<double> Y, List<double> Dx, List<double> Dy, List<double> Rotation, double? Length, bool ChangesLetters);

    private sealed class CollectedText
    {
        public List<Letter> Letters { get; } = [];
        public List<TextSpan> Styles { get; } = [];
        public List<Instructions> Instructions { get; } = [];
    }

    private void DrawText(SvgElement element, Dictionary<string, string> properties, SvgState state, List<DrawingStep> output)
    {
        if (CreateText(element, properties, state) is not { } text) return;
        if (_isMeasuring)
        {
            // The real font may be another one, but the size of the letters is about the same.
            if (PictureText.BoundsOf(PictureText.LayOut(text, MeasuringFonts), text.Matrix) is { } area) _measured = _measured?.Union(area) ?? area;
            return;
        }
        if (text.Spans.Any(s => s.Fill is not null || s.Stroke is not null)) output.Add(text);
    }

    private DrawingStep.Text? CreateText(SvgElement element, Dictionary<string, string> properties, SvgState state)
    {
        var collected = new CollectedText();
        Collect(element, properties, state, collected);

        // Like on a website, any number of spaces and line breaks count as one space, and none at the edges.
        var kept = new List<int>();
        var newIndex = new int[collected.Letters.Count + 1];
        for (var i = 0; i < collected.Letters.Count; i++)
        {
            newIndex[i] = kept.Count;
            var (character, _, keepsSpaces) = collected.Letters[i];
            if (character == ' ' && !keepsSpaces && (kept.Count == 0 || collected.Letters[kept[^1]].Character == ' ')) continue;
            kept.Add(i);
        }
        while (kept.Count > 0 && collected.Letters[kept[^1]] is { Character: ' ', KeepsSpaces: false }) kept.RemoveAt(kept.Count - 1);
        newIndex[^1] = kept.Count;
        if (kept.Count == 0) return null;
        for (var i = 0; i < newIndex.Length; i++) newIndex[i] = Math.Min(newIndex[i], kept.Count);

        var places = new LetterPlace[kept.Count];
        var hasPlaces = false;
        // Elements inside others come later, and their instructions count more.
        foreach (var instructions in collected.Instructions)
        {
            var (first, end, number) = (newIndex[instructions.Start], newIndex[instructions.End], 0);
            if (instructions is { X.Count: 0, Y.Count: 0, Dx.Count: 0, Dy.Count: 0, Rotation.Count: 0 }) continue;
            // Elements inside each other change the same letters again.
            _budget.AddPoints(end - first);
            for (var i = first; i < end; i++)
            {
                if (char.IsLowSurrogate(collected.Letters[kept[i]].Character)) continue;
                var (x, y, dx, dy, rotation) = (At(instructions.X), At(instructions.Y), At(instructions.Dx), At(instructions.Dy), At(instructions.Rotation) ?? (instructions.Rotation.Count > 0 ? instructions.Rotation[^1] : null));
                number++;
                if ((x ?? y ?? dx ?? dy ?? rotation) is null) continue;
                places[i] = new(x ?? places[i].X, y ?? places[i].Y, dx ?? places[i].Dx, dy ?? places[i].Dy, rotation ?? places[i].Rotation);
                hasPlaces = true;

                double? At(List<double> values) => number < values.Count ? values[number] : null;
            }
        }

        // The same as for lines: letters that are far away begin near 0, and the matrix moves them.
        var matrix = state.Matrix;
        if (places[0] is { X: { } left, Y: { } top } && (Math.Abs(left) > VectorPath.Far || Math.Abs(top) > VectorPath.Far))
        {
            matrix = Matrix.Translate(left, top).Then(matrix);
            if (!matrix.IsUsable) return null;
            for (var i = 0; i < places.Length; i++) places[i] = places[i] with { X = places[i].X - left, Y = places[i].Y - top };
        }

        var spans = new List<TextSpan>();
        for (var start = 0; start < kept.Count;)
        {
            var style = collected.Letters[kept[start]].Style;
            var end = start;
            var text = new StringBuilder();
            while (end < kept.Count && collected.Letters[kept[end]].Style == style) text.Append(collected.Letters[kept[end++]].Character);
            spans.Add(collected.Styles[style] with { Text = Repair(text.ToString()), Places = hasPlaces ? places[start..end] : null });
            start = end;
        }
        var lengths = collected.Instructions.Where(i => i.Length >= 0 && newIndex[i.End] > newIndex[i.Start]).Select(i => new TextLength(newIndex[i.Start], newIndex[i.End], i.Length!.Value, i.ChangesLetters)).ToList();
        _budget.AddPoints(lengths.Sum(l => (long)l.End - l.Start) * PointsPerLetter);
        return new(spans, lengths, matrix);
    }

    private void Collect(SvgElement element, Dictionary<string, string> properties, SvgState state, CollectedText text)
    {
        CheckStack();
        var (start, place) = (text.Letters.Count, text.Instructions.Count);
        List<double> Read(string name, double all, double most) =>
            properties.TryGetValue(name, out var value) ? SvgValues.Lengths(value)?.ConvertAll(l => VectorPath.Limit(ToPixels(l, state, all), most)) ?? NoValues : NoValues;
        var (x, y) = (Read("x", state.View.Width, VectorPath.FarthestInFile), Read("y", state.View.Height, VectorPath.FarthestInFile));
        var (dx, dy) = (Read("dx", state.View.Width, VectorPath.Farthest), Read("dy", state.View.Height, VectorPath.Farthest));
        // A text without a place begins at 0, 0.
        if (element.Name == "text") (x, y) = (x.Count > 0 ? x : [0], y.Count > 0 ? y : [0]);
        var rotation = properties.TryGetValue("rotate", out var angles) ? SvgValues.Numbers(angles) : NoValues;
        _budget.AddPoints(x.Count + y.Count + dx.Count + dy.Count + rotation.Count);

        int? style = null;
        foreach (var child in element.Children)
        {
            if (child.Name == SvgDocument.TextNode)
            {
                if (style is null)
                {
                    style = text.Styles.Count;
                    text.Styles.Add(StyleOf(element, properties, state));
                }
                _budget.AddPoints(child.Text!.Length * (long)PointsPerLetter);
                foreach (var c in child.Text) text.Letters.Add(new(SvgScanner.IsSpace(c) ? ' ' : c, style.Value, state.KeepsSpaces));
                continue;
            }
            if (child.Name is "textPath" or "tref") ReportFeature(child.Name);
            if (child.Name is not ("tspan" or "a") || !IsForEverybody(child)) continue;
            _budget.Add(new(Elements: 1));
            var inner = _styles.PropertiesOf(child);
            if (inner.GetValueOrDefault("display")?.Trim() == "none") continue;
            Collect(child, inner, Inherit(state, inner), text);
        }
        var length = Get(properties, "textLength", state, state.View.Width);
        text.Instructions.Insert(place, new(start, text.Letters.Count, x, y, dx, dy, rotation, length, properties.GetValueOrDefault("lengthAdjust")?.Trim() == "spacingAndGlyphs"));
    }

    private TextSpan StyleOf(SvgElement element, Dictionary<string, string> properties, SvgState state)
    {
        if (properties.GetValueOrDefault("text-decoration")?.Trim() is { Length: > 0 } and not "none") ReportFeature("text-decoration");
        if (state.IsVertical) ReportFeature("writing-mode");
        var baseline = element.Name == "text" ? null : ReadBaseline(properties.GetValueOrDefault("alignment-baseline"));
        var hasPen = state.Pen.Width > 0;
        var stroke = state.IsVisible && state.FontSize > 0 && hasPen ? PaintFor(state.Stroke, state.StrokeOpacity, state, bounds: null) : null;
        if (stroke is Paint.Gradient { Stops: var stops })
        {
            // The viewer in Chrome and Edge would not show such letters at all.
            ReportFeature("a gradient on the outline of letters");
            var middle = stops[stops.Count / 2];
            stroke = new Paint.Solid(middle.Color, middle.Opacity);
        }
        return new()
        {
            Text = "",
            Size = Math.Clamp(state.FontSize, 0, 1e5),
            // Illustrator says it in the name of the font, such as "MyriadPro-Bold".
            IsBold = state.FontWeight >= 600 || NameContains("Bold", "Black", "Heavy"),
            IsItalic = state.IsItalic || NameContains("Italic", "Oblique"),
            FontName = state.FontName,
            LetterSpacing = Limit(state.LetterSpacing),
            WordSpacing = Limit(state.WordSpacing),
            Anchor = state.Anchor,
            Baseline = baseline ?? state.Baseline,
            Shift = Limit(state.BaselineShift),
            Fill = state.IsVisible && state.FontSize > 0 ? PaintFor(state.Fill, state.FillOpacity, state, bounds: null) : null,
            Stroke = stroke,
            Pen = hasPen ? Limit(state.Pen, state.Matrix.Scale) : null,
            StrokesFirst = state.StrokesFirst,
        };

        bool NameContains(params ReadOnlySpan<string> words)
        {
            foreach (var word in words)
                if (state.FontName?.Contains(word, StringComparison.Ordinal) == true) return true;
            return false;
        }
    }

    private static double Limit(double value) => VectorPath.Limit(value, VectorPath.Farthest);

    private static TextBaseline? ReadBaseline(string? value) => value?.Trim() switch
    {
        "auto" or "baseline" or "alphabetic" => TextBaseline.Alphabetic,
        "middle" => TextBaseline.Middle,
        "central" => TextBaseline.Central,
        "hanging" => TextBaseline.Hanging,
        "mathematical" => TextBaseline.Mathematical,
        "text-before-edge" or "before-edge" or "text-top" => TextBaseline.Top,
        "text-after-edge" or "after-edge" or "text-bottom" or "ideographic" => TextBaseline.Bottom,
        _ => null,
    };

    /// <summary>Replaces what no font can show, because one wrong character in a file must not stop the whole document.</summary>
    private static string Repair(string text)
    {
        var isFine = true;
        for (var i = 0; i < text.Length && isFine; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) i++;
            else isFine = !char.IsControl(text[i]) && !char.IsSurrogate(text[i]) && text[i] is not ('\u2028' or '\u2029');
        }
        if (isFine) return text;
        var repaired = text.ToCharArray();
        for (var i = 0; i < repaired.Length; i++)
        {
            if (char.IsHighSurrogate(repaired[i]) && i + 1 < repaired.Length && char.IsLowSurrogate(repaired[i + 1])) i++;
            else if (char.IsControl(repaired[i]) || char.IsSurrogate(repaired[i]) || repaired[i] is '\u2028' or '\u2029') repaired[i] = ' ';
        }
        return new(repaired);
    }
}
