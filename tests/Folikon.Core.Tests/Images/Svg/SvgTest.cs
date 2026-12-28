using System.Text;
using Folikon.Core.Documents;
using Folikon.Core.Drawing;

namespace Folikon.Core.Tests.Images.Svg;

/// <summary>Helpers that load small SVG pictures and show their drawing steps as text.</summary>
internal static class SvgTest
{
    public static VectorPicture Load(string svg, List<Diagnostic>? reported = null) => VectorPicture.Load(Encoding.UTF8.GetBytes(svg), d => reported?.Add(d));

    /// <summary>A picture of 100 by 100 pixels with this content.</summary>
    public static VectorPicture Picture(string content, List<Diagnostic>? reported = null) =>
        Load($"<svg viewBox='0 0 100 100' xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink'>{content}</svg>", reported);

    /// <summary>The colours of all areas, such as "#FF0000 #00FF00".</summary>
    public static string Colors(VectorPicture picture) => string.Join(" ", All(picture.Steps).OfType<DrawingStep.Fill>().Select(f => Hex(((Paint.Solid)f.Paint).Color)));

    public static string Hex(RgbColor c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    public static IEnumerable<DrawingStep> All(IEnumerable<DrawingStep> steps) => steps.SelectMany(s => s switch
    {
        DrawingStep.Group g => All(g.Content).Prepend(s),
        DrawingStep.Clip c => All(c.Content).Prepend(s),
        DrawingStep.Mask m => All(m.Content).Prepend(s),
        _ => [s],
    });

    /// <summary>A path such as "M0 0 L10 0 Z", with one decimal.</summary>
    public static string Show(VectorPath path)
    {
        var (text, next) = (new List<string>(), 0);
        foreach (var verb in path.Verbs)
        {
            var count = verb switch { PathVerb.Close => 0, PathVerb.Curve => 3, _ => 1 };
            text.Add("MLCZ"[(int)verb] + string.Join(" ", Enumerable.Range(next, count).Select(i => FormattableString.Invariant($"{Math.Round(path.Points[i].X, 1) + 0} {Math.Round(path.Points[i].Y, 1) + 0}"))));
            next += count;
        }
        return string.Join(" ", text);
    }
}
