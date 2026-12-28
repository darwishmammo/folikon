using Folikon.Core.Documents;
using Folikon.Core.Drawing;

namespace Folikon.Core.Images.Svg;

/// <summary>Reads gradients. They can take their colours and places from each other.</summary>
internal sealed class SvgGradients(SvgDocument document, SvgStyles styles, SvgBudget budget, Func<SvgLength, SvgState, double, double> toPixels, Action<string> reportFeature)
{
    private const int LongestChain = 100;

    private readonly Dictionary<SvgElement, IReadOnlyList<GradientStop>> _stops = new(ReferenceEqualityComparer.Instance);

    /// <summary>The paint of a gradient for a shape.</summary>
    /// <param name="gradient">The element.</param>
    /// <param name="state">The units of the shape.</param>
    /// <param name="bounds">The rectangle around the shape, in its own units.</param>
    /// <param name="isForText">True if the rectangle is not known yet.</param>
    /// <returns>Null if it has no colours, or if it cannot be placed on this shape.</returns>
    public Paint? Create(SvgElement gradient, SvgState state, Area? bounds, bool isForText = false)
    {
        var chain = ChainOf(gradient);
        if (StopsOf(chain) is not { Count: > 0 } stops) return null;
        budget.AddPoints(stops.Count);
        var last = new Paint.Solid(stops[^1].Color, stops[^1].Opacity);
        if (stops.Count == 1) return last;

        var isBox = Find("gradientUnits")?.Trim() != "userSpaceOnUse";
        var matrix = state.Matrix;
        var isLater = isBox && isForText;
        if (isLater) matrix = Matrix.Identity;
        else if (isBox)
        {
            // Lines have no area that the gradient could fill.
            if (bounds is not { Width: > 0, Height: > 0 } box) return null;
            matrix = new Matrix(box.Width, 0, 0, box.Height, box.Left, box.Top).Then(matrix);
        }
        if (SvgValues.Transform(Find("gradientTransform", t => SvgValues.Transform(t) is not null)) is { } own) matrix = TurnAround(own).Then(matrix);
        if (!matrix.IsUsable) return null;
        if (Find("spreadMethod")?.Trim() is "reflect" or "repeat") reportFeature("spreadMethod");
        if (Find("color-interpolation")?.Trim() == "linearRGB") reportFeature("color-interpolation");

        var isLinear = gradient.Name == "linearGradient";
        if (isLinear)
        {
            var (x1, y1, x2, y2) = (Place("x1", 0, Direction.X), Place("y1", 0, Direction.Y), Place("x2", 100, Direction.X), Place("y2", 0, Direction.Y));
            if (x1 == x2 && y1 == y2) return last;
            var (startX, startY) = Begin(x1, y1);
            return matrix.IsUsable ? new Paint.Linear(x1 - startX, y1 - startY, x2 - startX, y2 - startY, stops, matrix) { IsForBox = isLater } : null;
        }
        var (x, y, radius) = (Place("cx", 50, Direction.X), Place("cy", 50, Direction.Y), Place("r", 50, Direction.None));
        var (focusX, focusY, focusRadius) = (Find("fx") is null ? x : Place("fx", 50, Direction.X), Find("fy") is null ? y : Place("fy", 50, Direction.Y), Math.Max(0, Place("fr", 0, Direction.None)));
        if (radius <= 0) return last;
        var (centerX, centerY) = Begin(x, y);
        if (!matrix.IsUsable) return null;
        (x, y, focusX, focusY) = (x - centerX, y - centerY, focusX - centerX, focusY - centerY);
        // The small circle has to be inside of the large one. On its edge, readers show a cone, so it stays a bit away.
        focusRadius = Math.Min(focusRadius, radius);
        var (distance, most) = (Math.Sqrt((focusX - x) * (focusX - x) + (focusY - y) * (focusY - y)), 0.999 * (radius - focusRadius));
        if (distance > most) (focusX, focusY) = (x + (focusX - x) * most / distance, y + (focusY - y) * most / distance);
        return new Paint.Radial(focusX, focusY, focusRadius, x, y, radius, stops, matrix) { IsForBox = isLater };

        // Readers calculate with seven digits. If the gradient is far away, the matrix moves it, so that its own numbers are small.
        (double X, double Y) Begin(double startX, double startY)
        {
            if (Math.Abs(startX) <= VectorPath.Far && Math.Abs(startY) <= VectorPath.Far) return default;
            matrix = Matrix.Translate(startX, startY).Then(matrix);
            return (startX, startY);
        }

        // An attribute comes from the first gradient that has a valid one. Those for places only from the same kind.
        string? Find(string name, Func<string, bool>? isValid = null)
        {
            foreach (var (element, properties) in chain)
            {
                if (element.Name is not ("linearGradient" or "radialGradient")) continue;
                if (name is "x1" or "y1" or "x2" or "y2" or "cx" or "cy" or "r" or "fx" or "fy" or "fr" && element.Name != gradient.Name) continue;
                if (properties.TryGetValue(name, out var value) && isValid?.Invoke(value) != false) return value;
            }
            return null;
        }

        double Place(string name, double usualPercent, Direction direction)
        {
            var length = SvgValues.Length(Find(name, v => SvgValues.Length(v) is not null)) ?? new(usualPercent, SvgUnit.Percent);
            var all = isBox ? 1 : direction switch { Direction.X => state.View.Width, Direction.Y => state.View.Height, _ => state.ViewDiagonal };
            return VectorPath.Limit(toPixels(length, state, all), VectorPath.FarthestInFile);
        }

        Matrix TurnAround(Matrix own)
        {
            if (SvgValues.Place(Find("transform-origin")) is not var (placeX, placeY)) return own;
            var (originX, originY) = isBox ? (toPixels(placeX, state, 1), toPixels(placeY, state, 1)) : (toPixels(placeX, state, state.View.Width), toPixels(placeY, state, state.View.Height));
            return Matrix.Translate(-originX, -originY).Then(own).Then(Matrix.Translate(originX, originY));
        }
    }

    private enum Direction { None, X, Y }

    private List<(SvgElement Element, Dictionary<string, string> Properties)> ChainOf(SvgElement gradient)
    {
        List<(SvgElement Element, Dictionary<string, string> Properties)> chain = [(gradient, styles.PropertiesOf(gradient))];
        while (chain.Count < LongestChain && chain[^1].Properties.GetValueOrDefault("href")?.Trim() is ['#', .. var id]
            && document.Find(id) is { Name: "linearGradient" or "radialGradient" } next && !chain.Exists(g => g.Element == next)) chain.Add((next, styles.PropertiesOf(next)));
        return chain;
    }

    /// <summary>The stops of the first gradient that has some.</summary>
    private IReadOnlyList<GradientStop> StopsOf(List<(SvgElement Element, Dictionary<string, string> Properties)> chain)
    {
        foreach (var (element, _) in chain)
        {
            if (!_stops.TryGetValue(element, out var stops)) _stops[element] = stops = ReadStops(element);
            if (stops.Count > 0) return stops;
        }
        return [];
    }

    private List<GradientStop> ReadStops(SvgElement gradient)
    {
        var stops = new List<GradientStop>();
        var last = 0.0;
        foreach (var stop in gradient.Children)
        {
            if (stop.Name != "stop") continue;
            // A stop cannot be before the one above it.
            last = Math.Max(last, Math.Clamp(SvgValues.Fraction(styles.PropertiesOf(stop).GetValueOrDefault("offset")) ?? 0, 0, 1));
            var (color, opacity) = ColorOf(stop);
            stops.Add(new(last, color, opacity * Math.Clamp(SvgValues.Fraction(Find(stop, "stop-opacity", isInherited: false)) ?? 1, 0, 1)));
        }
        return stops;
    }

    private (RgbColor Color, double Opacity) ColorOf(SvgElement stop)
    {
        var text = Find(stop, "stop-color", isInherited: false)?.Trim();
        if (text is not null && text.Equals("currentColor", StringComparison.OrdinalIgnoreCase)) text = Find(stop, "color", isInherited: true);
        return SvgValues.Color(text) ?? (default, 1);
    }

    /// <summary>The value of a property, which can come from the elements around it.</summary>
    private string? Find(SvgElement element, string name, bool isInherited)
    {
        for (SvgElement? current = element; current is not null; current = current.Parent)
        {
            var value = styles.PropertiesOf(current).GetValueOrDefault(name);
            if (value?.Trim() == "inherit" || value is null && isInherited) continue;
            return value;
        }
        return null;
    }
}
