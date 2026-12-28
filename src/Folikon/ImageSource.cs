using Folikon.Core.Drawing;
using Folikon.Core.Images;

namespace Folikon;

/// <summary>
/// A PNG, JPEG or SVG image. Images can be shared by documents and threads. An image that is used several
/// times in a document is only stored once in the file.
/// </summary>
/// <remarks>
/// SVG images, such as charts and logos, are sharp at any size. What Folikon cannot draw in them is left out and
/// reported in <see cref="PdfDocument.Warnings"/>. Nothing is ever loaded from other files or websites.
/// </remarks>
public sealed class ImageSource
{
    private const string UnnamedImage = "image";

    private ImageSource(byte[] data, string name)
    {
        Name = name;
        var warnings = new List<Diagnostic>();
        try { Image = VectorPicture.IsSvg(data) ? VectorPicture.Load(data, warnings.Add) : RasterImage.Load(data, warnings.Add); }
        catch (ImageException e) { throw new ImageException($"'{name}': {e.Message}", e); }
        Warnings = [.. warnings.Select(w => w with { Message = $"'{name}': {w.Message}" })];
    }

    /// <summary>What the image is called in error messages.</summary>
    public string Name { get; }

    /// <summary>The width in pixels. For an SVG image, it is the size on a screen, rounded up.</summary>
    public int Width => (int)Math.Ceiling(Image.Width);

    /// <summary>The height in pixels. For an SVG image, it is the size on a screen, rounded up.</summary>
    public int Height => (int)Math.Ceiling(Image.Height);

    internal IPicture Image { get; }

    internal IReadOnlyList<Diagnostic> Warnings { get; }

    /// <summary>Loads an image from a file.</summary>
    /// <param name="path">The PNG, JPEG or SVG file.</param>
    /// <exception cref="ImageException">The file is damaged or of another kind.</exception>
    public static ImageSource FromFile(string path) => new(File.ReadAllBytes(path), Path.GetFileName(path));

    /// <summary>Loads an image from the content of a file.</summary>
    /// <param name="data">The content of a PNG, JPEG or SVG file.</param>
    /// <param name="name">What to call the image in error messages.</param>
    /// <exception cref="ImageException">The data is damaged or of another kind.</exception>
    public static ImageSource FromBytes(byte[] data, string name = UnnamedImage)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(name);
        return new(data, name);
    }

    /// <summary>Loads an image from a stream, which stays open.</summary>
    /// <param name="stream">The content of a PNG, JPEG or SVG file.</param>
    /// <param name="name">What to call the image in error messages.</param>
    /// <exception cref="ImageException">The data is damaged or of another kind.</exception>
    public static ImageSource FromStream(Stream stream, string name = UnnamedImage)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(name);
        var data = new MemoryStream();
        stream.CopyTo(data);
        return new(data.ToArray(), name);
    }
}
