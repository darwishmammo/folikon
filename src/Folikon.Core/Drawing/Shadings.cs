using Folikon.Core.Documents;
using Folikon.Core.Objects;

namespace Folikon.Core.Drawing;

/// <summary>Describes gradients in the way of the PDF standard.</summary>
internal static class Shadings
{
    /// <summary>The colours of a gradient.</summary>
    public static PdfDictionary Colors(Paint.Gradient gradient, EmbeddedPictures pictures) => Create(gradient, "DeviceRGB", pictures, s => [s.Color.R / 255.0, s.Color.G / 255.0, s.Color.B / 255.0]);

    /// <summary>How opaque a gradient is, as grey: white is fully opaque.</summary>
    public static PdfDictionary Opacities(Paint.Gradient gradient, EmbeddedPictures pictures) => Create(gradient, "DeviceGray", pictures, s => [s.Opacity]);

    private static PdfDictionary Create(Paint.Gradient gradient, string colorSpace, EmbeddedPictures pictures, Func<GradientStop, double[]> valueOf)
    {
        var (type, place) = gradient switch
        {
            Paint.Linear l => (2, (double[])[l.X1, l.Y1, l.X2, l.Y2]),
            Paint.Radial r => (3, [r.FocusX, r.FocusY, r.FocusRadius, r.X, r.Y, r.Radius]),
            _ => throw new ArgumentException("This kind of gradient is not known.", nameof(gradient)),
        };
        return new PdfDictionary
        {
            ["ShadingType"] = new PdfInteger(type),
            ["ColorSpace"] = new PdfName(colorSpace),
            ["Coords"] = new PdfArray(place.Select(n => new PdfPrecise(n))),
            ["Function"] = pictures.FindFunction(gradient.Stops, colorSpace, () => Function(gradient.Stops, valueOf)),
            // The first and last colour go on without end.
            ["Extend"] = new PdfArray(new PdfBoolean(true), new PdfBoolean(true)),
        };
    }

    /// <summary>One function for each pair of neighbours. If two stops are at the same place, the colour jumps there.</summary>
    private static PdfDictionary Function(IReadOnlyList<GradientStop> stops, Func<GradientStop, double[]> valueOf)
    {
        // Outside of the gradient, the colours of the first and last stop count, even if another one is at the same place.
        const double edge = 1e-4;
        List<GradientStop> all = [stops[0] with { Offset = 0 }, .. stops.Skip(1).SkipLast(1).Select(s => s with { Offset = Math.Clamp(s.Offset, edge, 1 - edge) }), stops[^1] with { Offset = 1 }];
        if (stops[0].Offset > 0) all.Insert(1, stops[0]);
        if (stops[^1].Offset < 1) all.Insert(all.Count - 1, stops[^1]);
        var pairs = all.Zip(all.Skip(1)).Where(p => p.Second.Offset - p.First.Offset > 1e-6).ToList();
        var parts = pairs.ConvertAll(p => new PdfDictionary
        {
            ["FunctionType"] = new PdfInteger(2),
            ["Domain"] = Domain(),
            ["C0"] = Numbers(valueOf(p.First)),
            ["C1"] = Numbers(valueOf(p.Second)),
            ["N"] = new PdfInteger(1),
        });
        if (parts.Count == 1) return parts[0];
        return new PdfDictionary
        {
            ["FunctionType"] = new PdfInteger(3),
            ["Domain"] = Domain(),
            ["Functions"] = new PdfArray(parts),
            ["Bounds"] = Numbers(pairs.Skip(1).Select(p => p.First.Offset)),
            ["Encode"] = Numbers(pairs.SelectMany(_ => new double[] { 0, 1 })),
        };

        static PdfArray Domain() => Numbers([0, 1]);
        static PdfArray Numbers(IEnumerable<double> values) => new(values.Select(v => new PdfPrecise(v)));
    }
}
