using Folikon.Core.Documents;
using Folikon.Core.Files;
using Folikon.Core.Fonts;
using Folikon.Core.Images;
using Folikon.Core.Objects;

namespace Folikon.Core.Drawing;

/// <summary>A picture as it is in the file.</summary>
/// <param name="Name">What pages call it.</param>
/// <param name="HasTransparency">True if something behind the picture is visible through a part of it.</param>
/// <param name="HasPlace">True if it already is at its place. Otherwise it is a square with sides of 1, like an image.</param>
internal readonly record struct EmbeddedPicture(string Name, PdfReference Reference, bool HasTransparency, bool HasPlace);

/// <summary>The vector pictures of a document. Each one is written when it is first used, and only once.</summary>
/// <param name="file">The file.</param>
/// <param name="images">The images made of pixels.</param>
/// <param name="findFont">Finds a font of the document, or adds it.</param>
internal sealed class EmbeddedPictures(PdfFileWriter file, EmbeddedImages images, Func<FontFace, (string Name, EmbeddedFont Font)> findFont)
{
    /// <summary>What a picture draws.</summary>
    /// <param name="Matrix">From the units of the picture to a square with sides of 1. If the picture has masks, this is not part of the form yet.</param>
    internal readonly record struct Content(PdfReference Reference, bool HasTransparency, bool HasMask, Matrix Matrix);

    // With text, a picture depends on the fonts as well.
    private readonly Dictionary<(string Hash, object? Fonts), Content> _pictures = [];
    private readonly Dictionary<(int Content, Matrix Place), PdfReference> _placed = [];
    private readonly Dictionary<int, string> _names = [];
    private readonly Dictionary<(string, double), PdfReference> _opacities = [];
    private readonly Dictionary<string, Dictionary<IReadOnlyList<GradientStop>, PdfReference>> _functions = new(StringComparer.Ordinal);

    /// <summary>A picture for a page.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="fonts">The fonts for its texts.</param>
    /// <param name="place">From a square with sides of 1 to the place on the page.</param>
    public EmbeddedPicture Find(VectorPicture picture, IPictureFonts fonts, Matrix place)
    {
        var content = FindContent(picture, fonts);
        if (!content.HasMask) return new(NameOf(content.Reference), content.Reference, content.HasTransparency, HasPlace: false);
        // The programs of Apple forget how a page has placed something as soon as it uses a mask, but not the matrix of a form.
        // So each place gets a small form around the picture, which the page uses without a place of its own.
        var key = (content.Reference.Number, place);
        if (!_placed.TryGetValue(key, out var placed))
        {
            var form = new PictureForm(this, fonts, new(0, 0, picture.Width, picture.Height));
            form.DrawPicture(content.Reference);
            _placed[key] = placed = form.Finish(content.Matrix.Then(place), isGroup: false);
        }
        return new(NameOf(placed), placed, content.HasTransparency, HasPlace: true);
    }

    /// <summary>A picture inside another one.</summary>
    internal Content FindInside(IPicture picture, IPictureFonts fonts) => picture is VectorPicture vector
        ? FindContent(vector, fonts)
        : new(images.Find((RasterImage)picture).Reference, HasTransparency: false, HasMask: false, Matrix.Identity);

    private Content FindContent(VectorPicture picture, IPictureFonts fonts)
    {
        var key = (picture.ContentHash, picture.Texts.Count > 0 ? fonts.Key : null);
        if (_pictures.TryGetValue(key, out var known)) return known;
        var form = new PictureForm(this, fonts, new(0, 0, picture.Width, picture.Height));
        form.Draw(picture.Steps);
        // Like an image, the picture is a square with sides of 1, which each page maps to its place. In files, y grows upwards.
        var matrix = new Matrix(1 / picture.Width, 0, 0, -1 / picture.Height, 0, 1);
        return _pictures[key] = new(form.Finish(form.HasMask ? Matrix.Identity : matrix, isGroup: false), form.HasTransparency, form.HasMask, matrix);
    }

    private string NameOf(PdfReference form)
    {
        if (!_names.TryGetValue(form.Number, out var name)) _names[form.Number] = name = $"Fm{_names.Count + 1}";
        return name;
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
