using System.Buffers.Binary;
using System.Text;
using Folikon.Core.Documents;
using Folikon.Core.Drawing;

namespace Folikon.Core.Images.Svg;

/// <summary>The part of the reader for pictures inside the picture.</summary>
internal sealed partial class SvgReader
{
    private const int MaxPicturesInside = 5;

    // Null for those that cannot be read. The same picture can be there several times, but its text is long. So it is first
    // looked up by the place of the text in memory, which stays the same for each element.
    private readonly Dictionary<string, IPicture?> _pictures = new(StringComparer.Ordinal), _picturesByPlace = new(ReferenceEqualityComparer.Instance);

    private void DrawImage(Dictionary<string, string> properties, SvgState state, List<DrawingStep> output)
    {
        if (properties.GetValueOrDefault("href") is not { } link || FindPicture(link) is not { } picture) return;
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
        if (picture is RasterImage raster) _budget.Add(new(0, Pixels: (long)raster.Width * raster.Height));
        var image = new DrawingStep.Image(picture, place, 1);
        output.Add(how?.Contains("slice", StringComparison.Ordinal) == true ? new DrawingStep.Clip(area.Transform(state.Matrix), EvenOdd: false, [image]) : image);
    }

    /// <summary>The picture in an address such as "data:image/png;base64,…", or null with a warning.</summary>
    private IPicture? FindPicture(string link)
    {
        if (_picturesByPlace.TryGetValue(link, out var picture) || _pictures.TryGetValue(link, out picture))
        {
            // Loading it has counted what is in it once.
            if (picture is VectorPicture again) _budget.Add(again.Work);
            return _picturesByPlace[link] = picture;
        }
        var trimmed = link.Trim();
        if (!trimmed.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            if (trimmed.Length > 0) ReportLink(trimmed);
        }
        else
        {
            try { picture = Load(ReadData(trimmed)); }
            catch (Exception e) when (e is ImageException or FormatException)
            {
                _loading.Reports.Once("FOL010", "image", () => $"An image inside the SVG picture cannot be read, so it is missing. {e.Message}");
            }
        }
        return _pictures[link] = _picturesByPlace[link] = picture;
    }

    private IPicture Load(byte[] data)
    {
        if (VectorPicture.IsSvg(data)) return _loading.Level < MaxPicturesInside ? VectorPicture.Load(data, _loading with { Level = _loading.Level + 1 }) : throw new ImageException("There are too many SVG pictures inside each other.");
        // PNG files are unpacked, and a few kilobytes can become 50 megabytes. The size is at the beginning.
        if (PngDecoder.IsPng(data) && data.Length >= 24) _budget.AddLoadedPixels((long)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(16)) * BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(20)));
        return RasterImage.Load(data, _loading.Reports.Add);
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
