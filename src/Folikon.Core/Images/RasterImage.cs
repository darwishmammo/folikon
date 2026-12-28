using System.Security.Cryptography;
using Folikon.Core.Drawing;

namespace Folikon.Core.Images;

/// <summary>Unpacked pixels, row by row from the top left, with 8 bits for each value.</summary>
/// <param name="Channels">3 for red, green and blue, or 1 for grey.</param>
/// <param name="Colors">The colour values of all pixels.</param>
/// <param name="Alpha">How opaque each pixel is, or null if all are fully opaque.</param>
internal sealed record PixelData(int Channels, byte[] Colors, byte[]? Alpha);

/// <summary>A picture made of pixels. Never changes after loading, so threads and documents can share it.</summary>
internal sealed class RasterImage : IPicture
{
    private RasterImage(ReadOnlyMemory<byte> file) => ContentHash = Convert.ToHexString(SHA256.HashData(file.Span));

    /// <summary>The size as shown, after any rotation.</summary>
    public required int Width { get; init; }

    /// <inheritdoc cref="Width"/>
    public required int Height { get; init; }

    double IPicture.Width => Width;

    double IPicture.Height => Height;

    public PixelData? Pixels { get; private init; }
    public JpegData? Jpeg { get; private init; }

    /// <summary>
    /// Where the stored picture belongs. In PDF, an image is a square with sides of 1 and the origin at its bottom left. This
    /// turns that square until the picture is upright, because photos can be stored turned or mirrored.
    /// </summary>
    public Matrix Placement => Jpeg?.Orientation switch
    {
        2 => new(-1, 0, 0, 1, 1, 0),
        3 => new(-1, 0, 0, -1, 1, 1),
        4 => new(1, 0, 0, -1, 0, 1),
        5 => new(0, -1, -1, 0, 1, 1),
        6 => new(0, -1, 1, 0, 0, 1),
        7 => new(0, 1, 1, 0, 0, 0),
        8 => new(0, 1, -1, 0, 1, 0),
        _ => Matrix.Identity,
    };

    /// <summary>A checked ICC profile, or null if the colours are sRGB.</summary>
    public byte[]? ColorProfile { get; private init; }

    /// <summary>The same for files with the same content.</summary>
    public string ContentHash { get; }

    /// <summary>Reads an image file. Its content decides about the format, not its name.</summary>
    /// <param name="file">The complete file.</param>
    /// <param name="report">Receives warnings, for example about a damaged colour profile.</param>
    public static RasterImage Load(ReadOnlyMemory<byte> file, Action<Diagnostic>? report = null)
    {
        var data = file.Span;
        if (data.IsEmpty) throw new ImageException("The image file is empty.");
        if (PngDecoder.IsPng(data))
        {
            var png = PngDecoder.Decode(data);
            return new(file) { Width = png.Width, Height = png.Height, Pixels = png.Pixels, ColorProfile = Images.ColorProfile.Check(png.ColorProfile, png.Pixels.Channels, report) };
        }
        if (JpegReader.IsJpeg(data))
        {
            var (jpeg, profile) = JpegReader.Read(data);
            var (width, height) = jpeg.IsOnItsSide ? (jpeg.StoredHeight, jpeg.StoredWidth) : (jpeg.StoredWidth, jpeg.StoredHeight);
            return new(file) { Width = width, Height = height, Jpeg = jpeg, ColorProfile = Images.ColorProfile.Check(profile, jpeg.Channels, report) };
        }
        throw new ImageException(FormatOf(data) is { } format
            ? $"This is a {format} file, which Folikon cannot read. Convert it to PNG or JPEG."
            : "This is not an image that Folikon can read. Use a PNG, JPEG or SVG file.");
    }

    private static string? FormatOf(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith("GIF8"u8)) return "GIF";
        if (data.StartsWith("RIFF"u8) && data.Length >= 12 && data[8..].StartsWith("WEBP"u8)) return "WebP";
        if (data.StartsWith("II*\0"u8) || data.StartsWith("MM\0*"u8)) return "TIFF";
        if (data.StartsWith("%PDF"u8)) return "PDF";
        if (data.Length >= 12 && data[4..].StartsWith("ftyp"u8)) return data[8..].StartsWith("avif"u8) ? "AVIF" : "HEIC";
        return data.StartsWith("BM"u8) ? "BMP" : null;
    }
}
