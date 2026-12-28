using Folikon.Core.Files;
using Folikon.Core.Images;
using Folikon.Core.Objects;

namespace Folikon.Core.Drawing;

/// <summary>A picture as it is in the file.</summary>
/// <param name="Name">What pages call it.</param>
/// <param name="HasTransparency">True if something behind the picture is visible through a part of it.</param>
internal readonly record struct EmbeddedPicture(string Name, PdfReference Reference, bool HasTransparency);

/// <summary>The vector pictures of a document. Each one is written when it is first used, and only once.</summary>
internal sealed class EmbeddedPictures(PdfFileWriter file, EmbeddedImages images)
{
    private readonly Dictionary<string, EmbeddedPicture> _pictures = new(StringComparer.Ordinal);
    private readonly Dictionary<(double, double), PdfReference> _opacities = [];

    public EmbeddedPicture Find(VectorPicture picture)
    {
        if (_pictures.TryGetValue(picture.ContentHash, out var known)) return known;
        var form = new PictureForm(this, new(0, 0, picture.Width, picture.Height));
        form.Draw(picture.Steps);
        // Like an image, the picture is a square with sides of 1, which each page maps to its place. In files, y grows upwards.
        var reference = form.Finish(new Matrix(1 / picture.Width, 0, 0, -1 / picture.Height, 0, 1), isGroup: false);
        return _pictures[picture.ContentHash] = new($"Fm{_pictures.Count + 1}", reference, form.HasTransparency);
    }

    /// <summary>A picture inside another one.</summary>
    internal (PdfReference Reference, bool HasTransparency) Find(IPicture picture) => picture is VectorPicture vector
        ? Find(vector) is var found ? (found.Reference, found.HasTransparency) : default
        : (images.Find((RasterImage)picture).Reference, false);

    internal PdfReference Add(PdfDictionary dictionary, byte[] content) => file.AddCompressed(dictionary, content);

    internal PdfReference Add(PdfDictionary dictionary) => file.Add(dictionary);

    /// <summary>The setting for an opacity of areas and one of lines.</summary>
    internal PdfReference OpacityOf(double fill, double stroke)
    {
        if (!_opacities.TryGetValue((fill, stroke), out var reference))
            _opacities[(fill, stroke)] = reference = file.Add(new PdfDictionary { ["Type"] = new PdfName("ExtGState"), ["ca"] = new PdfReal(fill), ["CA"] = new PdfReal(stroke) });
        return reference;
    }
}
