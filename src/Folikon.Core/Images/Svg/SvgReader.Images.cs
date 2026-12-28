using System.Text;
using Folikon.Core.Documents;
using Folikon.Core.Drawing;

namespace Folikon.Core.Images.Svg;

/// <summary>The part of the reader for pictures inside the picture.</summary>
internal sealed partial class SvgReader
{
    private const int MaxPicturesInside = 5;

    // Null for those that cannot be read.
    private readonly Dictionary<string, IPicture?> _pictures = new(StringComparer.Ordinal);
    private int _level;

    private void DrawImage(Dictionary<string, string> properties, SvgState state, List<DrawingStep> output)
    {
        if (properties.GetValueOrDefault("href")?.Trim() is not { Length: > 0 } link || FindPicture(link) is not { } picture) return;
        double? width = Get(properties, "width", state, state.View.Width), height = Get(properties, "height", state, state.View.Height);
        if (width <= 0 || height <= 0) return;
        // Like on a website: without a size, it is as large as it is, and one side is enough for both.
        var (w, h) = (width ?? (height is { } a ? a * picture.Width / picture.Height : picture.Width), height ?? (width is { } b ? b * picture.Height / picture.Width : picture.Height));
        var (x, y) = (Get(properties, "x", state, state.View.Width) ?? 0, Get(properties, "y", state, state.View.Height) ?? 0);
        var area = VectorPath.Rectangle(x, y, w, h);
        if (_isMeasuring)
        {
            Measure(area, state.Matrix);
            return;
        }
        if (!state.IsVisible) return;

        var how = properties.GetValueOrDefault("preserveAspectRatio");
        var place = Matrix.Scaling(picture.Width, picture.Height).Then(Fit(new(0, 0, picture.Width, picture.Height), w, h, how)).Then(Matrix.Translate(x, y)).Then(state.Matrix);
        if (!place.IsUsable) return;
        var image = new DrawingStep.Image(picture, place, 1);
        output.Add(how?.Contains("slice", StringComparison.Ordinal) == true ? new DrawingStep.Clip(area.Transform(state.Matrix), EvenOdd: false, [image]) : image);
    }

    /// <summary>The picture in an address such as "data:image/png;base64,…", or null with a warning.</summary>
    private IPicture? FindPicture(string link)
    {
        if (!link.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            ReportLink(link);
            return null;
        }
        if (_pictures.TryGetValue(link, out var known)) return known;
        try { return _pictures[link] = Load(ReadData(link)); }
        catch (Exception e) when (e is ImageException or FormatException)
        {
            ReportOnce("image", "FOL010", $"An image inside the SVG picture cannot be read, so it is missing. {e.Message}");
            return _pictures[link] = null;
        }
    }

    private IPicture Load(byte[] data)
    {
        if (!VectorPicture.IsSvg(data)) return RasterImage.Load(data, _report);
        if (_level >= MaxPicturesInside) throw new ImageException("There are too many SVG pictures inside each other.");
        return VectorPicture.Load(data, _report, _level + 1);
    }

    private static byte[] ReadData(string link)
    {
        var comma = link.IndexOf(',', StringComparison.Ordinal);
        if (comma < 0) throw new ImageException("Its address is incomplete.");
        // Some programs also encode the plus signs and line breaks.
        var content = Uri.UnescapeDataString(link[(comma + 1)..]);
        return link.AsSpan(0, comma).TrimEnd().EndsWith(";base64", StringComparison.OrdinalIgnoreCase) ? Convert.FromBase64String(content) : Encoding.UTF8.GetBytes(content);
    }
}
