using Folikon.Core.Images;

namespace Folikon;

/// <summary>
/// A PNG or JPEG image. Images can be shared by documents and threads. An image that is used several
/// times in a document is only stored once in the file.
/// </summary>
public sealed class ImageSource
{
    private const string UnnamedImage = "image";

    private ImageSource(byte[] data, string name)
    {
        Name = name;
        var warnings = new List<Diagnostic>();
        try { Image = RasterImage.Load(data, warnings.Add); }
        catch (ImageException e) { throw new ImageException($"'{name}': {e.Message}", e); }
        Warnings = [.. warnings.Select(w => w with { Message = $"'{name}': {w.Message}" })];
    }

    /// <summary>What the image is called in error messages.</summary>
    public string Name { get; }

    /// <summary>The width in pixels.</summary>
    public int Width => Image.Width;

    /// <summary>The height in pixels.</summary>
    public int Height => Image.Height;

    internal RasterImage Image { get; }

    internal IReadOnlyList<Diagnostic> Warnings { get; }

    /// <summary>Loads an image from a file.</summary>
    /// <param name="path">The PNG or JPEG file.</param>
    /// <exception cref="ImageException">The file is damaged or of another kind.</exception>
    public static ImageSource FromFile(string path) => new(File.ReadAllBytes(path), Path.GetFileName(path));

    /// <summary>Loads an image from the content of a file.</summary>
    /// <param name="data">The content of a PNG or JPEG file.</param>
    /// <param name="name">What to call the image in error messages.</param>
    /// <exception cref="ImageException">The data is damaged or of another kind.</exception>
    public static ImageSource FromBytes(byte[] data, string name = UnnamedImage)
    {
        ArgumentNullException.ThrowIfNull(data);
        return new(data, name);
    }

    /// <summary>Loads an image from a stream, which stays open.</summary>
    /// <param name="stream">The content of a PNG or JPEG file.</param>
    /// <param name="name">What to call the image in error messages.</param>
    /// <exception cref="ImageException">The data is damaged or of another kind.</exception>
    public static ImageSource FromStream(Stream stream, string name = UnnamedImage)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var data = new MemoryStream();
        stream.CopyTo(data);
        return new(data.ToArray(), name);
    }
}
