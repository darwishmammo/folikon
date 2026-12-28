using System.Security.Cryptography;
using Folikon.Core.Files;
using Folikon.Core.Objects;

namespace Folikon.Core.Images;

/// <summary>The images of a document. Each one is written when it is first used, and only once.</summary>
internal sealed class EmbeddedImages(PdfFileWriter writer)
{
    private readonly Dictionary<string, (string Name, PdfReference Reference)> _images = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PdfReference> _profiles = new(StringComparer.Ordinal);

    public (string Name, PdfReference Reference) Find(RasterImage image)
    {
        if (!_images.TryGetValue(image.ContentHash, out var known))
            _images[image.ContentHash] = known = ($"Im{_images.Count + 1}", image.Jpeg is { } jpeg ? Write(image, jpeg) : Write(image, image.Pixels!));
        return known;
    }

    private PdfReference Write(RasterImage image, JpegData jpeg)
    {
        var dictionary = Describe(jpeg.StoredWidth, jpeg.StoredHeight, ColorSpace(image, jpeg.Channels));
        dictionary["Filter"] = new PdfName("DCTDecode");
        if (jpeg.HasPlainRgb) dictionary["DecodeParms"] = new PdfDictionary { ["ColorTransform"] = new PdfInteger(0) };
        return writer.Add(new PdfStream(dictionary, jpeg.File));
    }

    private PdfReference Write(RasterImage image, PixelData pixels)
    {
        var dictionary = Describe(image.Width, image.Height, ColorSpace(image, pixels.Channels));
        if (pixels.Alpha is { } alpha)
            dictionary["SMask"] = Compress(Describe(image.Width, image.Height, new PdfName("DeviceGray")), alpha, image.Width, 1);
        return Compress(dictionary, pixels.Colors, image.Width, pixels.Channels);
    }

    private static PdfDictionary Describe(int width, int height, PdfObject colorSpace) => new()
    {
        ["Type"] = new PdfName("XObject"),
        ["Subtype"] = new PdfName("Image"),
        ["Width"] = new PdfInteger(width),
        ["Height"] = new PdfInteger(height),
        ["ColorSpace"] = colorSpace,
        ["BitsPerComponent"] = new PdfInteger(8),
    };

    private PdfObject ColorSpace(RasterImage image, int channels)
    {
        var plain = new PdfName(channels == 1 ? "DeviceGray" : "DeviceRGB");
        if (image.ColorProfile is not { } profile) return plain;
        var hash = Convert.ToHexString(SHA256.HashData(profile));
        if (!_profiles.TryGetValue(hash, out var reference))
            _profiles[hash] = reference = writer.AddCompressed(new PdfDictionary { ["N"] = new PdfInteger(channels), ["Alternate"] = plain }, profile);
        return new PdfArray(new PdfName("ICCBased"), reference);
    }

    /// <summary>Stores pixels the way PNG files do: each row as the difference from its neighbours, which compresses much better.</summary>
    private PdfReference Compress(PdfDictionary dictionary, byte[] pixels, int width, int channels)
    {
        const int pngPrediction = 15;
        dictionary["DecodeParms"] = new PdfDictionary
        {
            ["Predictor"] = new PdfInteger(pngPrediction),
            ["Colors"] = new PdfInteger(channels),
            ["BitsPerComponent"] = new PdfInteger(8),
            ["Columns"] = new PdfInteger(width),
        };
        return writer.AddCompressed(dictionary, stream => PngFilter.Write(stream, pixels, width * channels, channels));
    }
}
