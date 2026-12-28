using Folikon.Core.Documents;
using Folikon.Core.Drawing;

namespace Folikon.Core.Images.Svg;

/// <summary>The part of the reader for clipping paths, which show only a part of an element.</summary>
internal sealed partial class SvgReader
{
    // Many clipping paths are often in the same place.
    private readonly Dictionary<SvgElement, SvgState> _states = new(ReferenceEqualityComparer.Instance);

    // While something is measured, shapes only make this area larger.
    private Area? _measured;
    private bool _isMeasuring;

    /// <summary>Cuts off what is outside of the clipping path of an element, if it has one.</summary>
    /// <param name="element">The element.</param>
    /// <param name="value">What it says about its clipping path.</param>
    /// <param name="state">The units of the element.</param>
    /// <param name="content">The steps that draw the element.</param>
    /// <param name="bounds">Finds the rectangle around the element, in its own units.</param>
    private List<DrawingStep> Clip(SvgElement element, string? value, SvgState state, List<DrawingStep> content, Func<Area?> bounds)
    {
        if (value is null || content.Count == 0 || value.Trim() == "none") return content;
        if (SvgPaint.ReadReference(value.Trim(), out _) is not { } id)
        {
            ReportFeature("clip-path with a shape");
            return content;
        }
        if (_document.Find(id) is not { Name: "clipPath" } path) return content;
        // A path that needs itself would never end.
        if (!Open(path)) return content;
        try
        {
            var properties = _styles.PropertiesOf(path);
            var inner = StateOf(path) with { Matrix = state.Matrix, View = state.View };
            inner = inner with { Matrix = ReadTransform(properties, inner, isRoot: false).Then(inner.Matrix) };
            if (properties.GetValueOrDefault("clipPathUnits")?.Trim() == "objectBoundingBox")
            {
                if (bounds() is not { Width: > 0, Height: > 0 } box) return [];
                inner = inner with { Matrix = new Matrix(box.Width, 0, 0, box.Height, box.Left, box.Top).Then(inner.Matrix) };
            }
            if (!inner.Matrix.IsUsable) return [];

            var shape = new List<DrawingStep>();
            foreach (var child in path.Children) AddClipShape(child, inner, shape);
            if (shape.Count == 0) return [];
            DrawingStep clipped = Unite(shape) is var (area, isEvenOdd) ? new DrawingStep.Clip(area, isEvenOdd, content) : new DrawingStep.Mask(shape, content);
            // The clipping path can have one itself, and then only what is inside both is visible.
            return Clip(path, properties.GetValueOrDefault("clip-path"), state, [clipped], bounds);
        }
        finally { _open.Remove(path); }
    }

    /// <summary>Adds one shape of a clipping path. Only its outline counts, not how it is painted.</summary>
    private void AddClipShape(SvgElement element, SvgState around, List<DrawingStep> shape)
    {
        if (element.Name is not ("path" or "rect" or "circle" or "ellipse" or "line" or "polyline" or "polygon" or "text" or "use")) return;
        _budget.Add(new(Elements: 1));
        if (!Open(element)) return;
        try
        {
            var properties = _styles.PropertiesOf(element);
            if (properties.GetValueOrDefault("display")?.Trim() == "none") return;
            var state = Inherit(around, properties);
            state = state with { Matrix = ReadTransform(properties, state, isRoot: false).Then(state.Matrix) };
            if (!state.Matrix.IsUsable) return;

            var own = new List<DrawingStep>();
            Func<Area?> bounds = () => null;
            if (element.Name == "use")
            {
                if (properties.GetValueOrDefault("href")?.Trim() is not ['#', .. var id] || _document.Find(id) is not { Name: not "use" } target) return;
                var (x, y) = (Get(properties, "x", state, state.View.Width) ?? 0, Get(properties, "y", state, state.View.Height) ?? 0);
                AddClipShape(target, state with { Matrix = Matrix.Translate(x, y).Then(state.Matrix) }, own);
            }
            else if (element.Name == "text")
            {
                if (CreateText(element, properties, state) is not { } text) return;
                // Whatever its colour is, each visible letter counts.
                own.Add(text with { Spans = [.. text.Spans.Select(s => s with { Fill = s.Fill is null && s.Stroke is null ? null : new Paint.Solid(default, 1), Stroke = null })] });
                bounds = () => PictureText.BoundsOf(PictureText.LayOut(text, MeasuringFonts), text.Matrix == state.Matrix ? Matrix.Identity : text.Matrix.Then(state.Matrix.Inverse()));
            }
            else if (state.IsVisible && CreatePath(element.Name, properties, state) is { IsEmpty: false } path)
            {
                _budget.AddPoints(path.Points.Count);
                bounds = path.Bounds;
                if (element.Name != "line" && path.Transform(state.Matrix).Limit() is { } limited) own.Add(new DrawingStep.Fill(limited, new Paint.Solid(default, 1), state.IsClipEvenOdd));
            }
            shape.AddRange(Clip(element, properties.GetValueOrDefault("clip-path"), state, own, bounds));
        }
        finally { _open.Remove(element); }
    }

    /// <summary>All shapes as a single path, or null if that is not possible: where shapes overlap, one path can have holes.</summary>
    private static (VectorPath Path, bool IsEvenOdd)? Unite(List<DrawingStep> shape)
    {
        if (shape is [DrawingStep.Fill single]) return (single.Path, single.EvenOdd);
        const int most = 50;
        if (shape.Count > most) return null;
        var (united, areas) = (new VectorPath(), new List<Area>());
        foreach (var step in shape)
        {
            if (step is not DrawingStep.Fill { EvenOdd: false } fill || fill.Path.Bounds() is not { } area) return null;
            if (areas.Exists(a => a.Left < area.Right && area.Left < a.Right && a.Top < area.Bottom && area.Top < a.Bottom)) return null;
            areas.Add(area);
            united.Append(fill.Path);
        }
        return (united, false);
    }

    /// <summary>What an element gets from those around it in the file, for elements that are not drawn where they are.</summary>
    private SvgState StateOf(SvgElement element)
    {
        var (chain, state) = (new Stack<SvgElement>(), new SvgState { View = _size });
        for (SvgElement? current = element; current is not null; current = current.Parent)
        {
            if (_states.TryGetValue(current, out var known))
            {
                state = known;
                break;
            }
            chain.Push(current);
        }
        foreach (var current in chain) _states[current] = state = Inherit(state, _styles.PropertiesOf(current));
        return state;
    }

    /// <summary>The rectangle around everything in an element, in its own units. Lines count without their width.</summary>
    private Area? BoundsOf(SvgElement element, Dictionary<string, string> properties, SvgState state, Dictionary<string, string>? use)
    {
        var (outerArea, wasMeasuring) = (_measured, _isMeasuring);
        (_measured, _isMeasuring) = (null, true);
        try
        {
            DrawContent(element, properties, state with { Matrix = Matrix.Identity }, [], use);
            return _measured;
        }
        finally { (_measured, _isMeasuring) = (outerArea, wasMeasuring); }
    }

    private void Measure(VectorPath path, Matrix matrix)
    {
        if (path.Transform(matrix).Bounds() is { } area) _measured = _measured?.Union(area) ?? area;
    }
}
