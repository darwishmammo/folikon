using Folikon.Core.Documents;
using Folikon.Core.Files;
using Folikon.Core.Fonts;
using Folikon.Core.Images;
using Folikon.Core.Objects;

namespace Folikon.Core.Drawing;

/// <summary>A picture as it is in the file.</summary>
/// <param name="Name">What pages call it.</param>
/// <param name="HasTransparency">True if something behind the picture is visible through a part of it.</param>
internal readonly record struct EmbeddedPicture(string Name, PdfReference Reference, bool HasTransparency);

/// <summary>The vector pictures of a document. Each one is written when it is first used, and only once.</summary>
/// <param name="file">The file.</param>
/// <param name="images">The images made of pixels.</param>
/// <param name="findFont">Finds a font of the document, or adds it.</param>
internal sealed class EmbeddedPictures(PdfFileWriter file, EmbeddedImages images, Func<FontFace, (string Name, EmbeddedFont Font)> findFont)
{
    // With text, a picture depends on the fonts as well.
    private readonly Dictionary<(string Hash, object? Fonts), EmbeddedPicture> _pictures = [];
    private readonly Dictionary<(string, double), PdfReference> _opacities = [];
    private readonly Dictionary<string, Dictionary<IReadOnlyList<GradientStop>, PdfReference>> _functions = new(StringComparer.Ordinal);

    public EmbeddedPicture Find(VectorPicture picture, IPictureFonts fonts)
    {
        var key = (picture.ContentHash, picture.Texts.Count > 0 ? fonts.Key : null);
        if (_pictures.TryGetValue(key, out var known)) return known;
        var form = new PictureForm(this, fonts, new(0, 0, picture.Width, picture.Height));
        form.Draw(picture.Steps);
        // Like an image, the picture is a square with sides of 1, which each page maps to its place. In files, y grows upwards.
        var reference = form.Finish(new Matrix(1 / picture.Width, 0, 0, -1 / picture.Height, 0, 1), isGroup: false);
        return _pictures[key] = new($"Fm{_pictures.Count + 1}", reference, form.HasTransparency);
    }

    /// <summary>A picture inside another one.</summary>
    internal (PdfReference Reference, bool HasTransparency) FindInside(IPicture picture, IPictureFonts fonts)
    {
        if (picture is not VectorPicture vector) return (images.Find((RasterImage)picture).Reference, false);
        var found = Find(vector, fonts);
        return (found.Reference, found.HasTransparency);
    }

    internal (string Name, EmbeddedFont Font) FindFont(FontFace face) => findFont(face);

    internal PdfReference Add(PdfDictionary dictionary, ReadOnlyMemory<byte> content) => file.AddCompressed(dictionary, content);

    internal PdfReference Add(PdfDictionary dictionary) => file.Add(dictionary);

    /// <summary>The function for the colours of a gradient. Many shapes can have the same one, each at its own place.</summary>
    internal PdfReference FindFunction(IReadOnlyList<GradientStop> stops, string colorSpace, Func<PdfDictionary> create)
    {
        if (!_functions.TryGetValue(colorSpace, out var known)) _functions[colorSpace] = known = new(ReferenceEqualityComparer.Instance);
        return known.TryGetValue(stops, out var function) ? function : known[stops] = file.Add(create());
    }

    /// <summary>The setting for an opacity.</summary>
    /// <param name="kind">"ca" for areas, or "CA" for lines.</param>
    /// <param name="opacity">From 0 to 1.</param>
    internal PdfReference FindOpacity(string kind, double opacity)
    {
        if (!_opacities.TryGetValue((kind, opacity), out var reference))
            _opacities[(kind, opacity)] = reference = file.Add(new PdfDictionary { ["Type"] = new PdfName("ExtGState"), [kind] = new PdfReal(opacity) });
        return reference;
    }
}
