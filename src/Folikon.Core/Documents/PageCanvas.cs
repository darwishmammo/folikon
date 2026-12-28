using Folikon.Core.Drawing;
using Folikon.Core.Fonts;
using Folikon.Core.Images;
using Folikon.Core.Objects;
using Folikon.Core.Text;

namespace Folikon.Core.Documents;

internal readonly record struct RgbColor(byte R, byte G, byte B);

/// <summary>Why something that screen readers skip is on the page.</summary>
internal enum DecorationKind { Layout, Header, Footer }

/// <summary>
/// Draws on one page. Positions are in points (1/72 inch) from the top left corner, and text is
/// placed by its baseline. Everything drawn is either tagged with its meaning or marked as
/// decoration, so an untagged document cannot be made by accident.
/// </summary>
internal sealed class PageCanvas
{
    /// <summary>PDF/A wants every annotation to be printed, although a link shows nothing.</summary>
    private const int PrintFlag = 4;

    private readonly DocumentWriter _document;
    private readonly PdfOutput _content;
    private readonly SortedDictionary<string, PdfReference> _fonts = new(StringComparer.Ordinal), _images = new(StringComparer.Ordinal);
    private readonly List<StructureElement> _contentOwners = [];
    private readonly List<LinkArea> _links = [];
    private readonly double _height;
    private readonly int _pageIndex;

    /// <summary>True for a <see cref="LaterDrawing"/>. The page already says that all of it is decoration.</summary>
    private readonly bool _isLater;
    private int _places;

    /// <param name="document">The document.</param>
    /// <param name="content">Receives what is drawn. It is empty.</param>
    /// <param name="pageIndex">The number of the page, from 0.</param>
    /// <param name="width">The width in points.</param>
    /// <param name="height">The height in points.</param>
    /// <param name="isLater">True if the page is already sent, and this is a place on it.</param>
    internal PageCanvas(DocumentWriter document, PdfOutput content, int pageIndex, double width, double height, bool isLater = false) =>
        (_document, _content, _pageIndex, Width, _height, _isLater) = (document, content, pageIndex, width, height, isLater);

    /// <summary>An area that leads somewhere, without its number, which only is known when the page is finished.</summary>
    internal readonly record struct LinkArea(PdfReference Reference, StructureElement Element, PdfDictionary Annotation);

    public double Width { get; }
    public double Height => _height;

    /// <summary>Applies to everything drawn as decoration from now on.</summary>
    public DecorationKind Decoration { get; set; }

    /// <summary>
    /// True while something is drawn that was already read before, such as the header of a table on its second
    /// page. Everything is then decoration, even if it has an element.
    /// </summary>
    public bool IsRepeated { get; set; }

    internal IReadOnlyDictionary<string, PdfReference> Fonts => _fonts;
    internal IReadOnlyDictionary<string, PdfReference> Images => _images;

    /// <summary>For each piece of tagged content, by number, the element it belongs to.</summary>
    internal IReadOnlyList<StructureElement> ContentOwners => _contentOwners;

    internal IReadOnlyList<LinkArea> Links => _links;

    /// <summary>True if a vector picture on the page lets something behind it shine through.</summary>
    internal bool HasTransparency { get; private set; }

    internal bool IsFinished { get; set; }

    /// <summary>Draws text that is part of the document's content.</summary>
    public void DrawText(StructureElement element, double x, double y, double size, RgbColor color, ShapedRun run)
    {
        if (element.Type == StructureType.Document)
            throw new ArgumentException("Text cannot be added to the document itself. Add a heading or paragraph with AddChild and draw into that.", nameof(element));
        CheckDocument(element);
        CheckNotFinished();
        var text = Prepare(x, y, size, run);
        if (IsRepeated) BeginDecoration();
        else BeginContent(element);
        WriteText(x, y, size, color, text);
        End();
    }

    /// <summary>
    /// Keeps a place for decoration that is only known when all pages are there. It covers the whole page.
    /// </summary>
    /// <param name="kind">What it will be.</param>
    public LaterDrawing ReserveDecoration(DecorationKind kind)
    {
        CheckNotFinished();
        if (_isLater) throw new InvalidOperationException("A place that is drawn later cannot contain another one.");
        var place = new LaterDrawing(_document.ReserveObject(), _pageIndex, Width, Height, kind);
        var name = $"L{++_places}";
        _images[name] = place.Reference;
        (var before, Decoration) = (Decoration, kind);
        BeginDecoration();
        _content.WriteName(name);
        Operator("Do"u8);
        End();
        Decoration = before;
        _document.AddLater(place);
        return place;
    }

    /// <summary>Draws an image or a vector picture. Without a figure it is decoration, which screen readers skip.</summary>
    /// <param name="figure">The element that describes it.</param>
    /// <param name="picture">The picture.</param>
    /// <param name="fonts">The fonts for text in a vector picture. Without them, it is the built-in one.</param>
    public void DrawImage(StructureElement? figure, IPicture picture, double x, double y, double width, double height, IPictureFonts? fonts = null)
    {
        if (figure is not null && figure.Type != StructureType.Figure)
            throw new ArgumentException("An image needs an element of the type Figure, or none if it is decoration.", nameof(figure));
        if (figure is not null) CheckDocument(figure);
        CheckNotFinished();
        CheckPlace(x, y);
        CheckSize(width, nameof(width));
        CheckSize(height, nameof(height));
        double left = x, bottom = _height - y - height, right = x + width, top = _height - y;
        // An image is a square with sides of 1, which this maps to its place.
        var m = ((picture as RasterImage)?.Placement ?? Matrix.Identity).Then(new(width, 0, 0, height, left, bottom));
        PdfReference reference;
        string name;
        var hasPlace = false;
        if (picture is VectorPicture vector)
        {
            (name, reference, var hasTransparency, hasPlace) = _document.FindPicture(vector, fonts ?? new BuiltInPictureFonts(), m);
            HasTransparency |= hasTransparency;
        }
        else (name, reference) = _document.FindImage((RasterImage)picture);
        _images[name] = reference;

        if (figure is null || IsRepeated) BeginDecoration();
        else
        {
            BeginContent(figure);
            figure.Bounds = (left, bottom, right, top);
        }
        if (!hasPlace)
        {
            Operator("q"u8);
            Operator("cm"u8, m.A, m.B, m.C, m.D, m.E, m.F);
        }
        _content.WriteName(name);
        Operator("Do"u8);
        if (!hasPlace) Operator("Q"u8);
        End();
    }

    /// <summary>Draws text that screen readers skip, such as page numbers.</summary>
    public void DrawDecorationText(double x, double y, double size, RgbColor color, ShapedRun run)
    {
        CheckNotFinished();
        var text = Prepare(x, y, size, run);
        BeginDecoration();
        WriteText(x, y, size, color, text);
        End();
    }

    /// <summary>Fills a rectangle, for lines and backgrounds. Screen readers skip it.</summary>
    public void FillDecoration(double x, double y, double width, double height, RgbColor color)
    {
        CheckNotFinished();
        CheckPlace(x, y);
        CheckSize(width, nameof(width), mayBeZero: true);
        CheckSize(height, nameof(height), mayBeZero: true);
        BeginDecoration();
        SetColor(color);
        Operator("re"u8, x, _height - y - height, width, height);
        Operator("f"u8);
        End();
    }

    /// <summary>
    /// Makes an area of the page lead somewhere. A link over several lines has one area for each of them. Does nothing
    /// for repeated content, because the link was already read.
    /// </summary>
    /// <param name="link">The element with the text or picture of the link.</param>
    /// <param name="target">Where it leads.</param>
    /// <param name="description">What readers show or say about it, such as its text and address.</param>
    public void AddLink(StructureElement link, LinkTarget target, string description, double x, double y, double width, double height)
    {
        if (link.Type != StructureType.Link) throw new ArgumentException("A link needs an element of the type Link.", nameof(link));
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        CheckDocument(link);
        CheckNotFinished();
        CheckPlace(x, y);
        CheckSize(width, nameof(width));
        CheckSize(height, nameof(height));
        PdfString.CheckSize(description, "description of a link");
        if (target is LinkTarget.Web web) PdfString.CheckSize(LinkTarget.ToAscii(web.Uri), "address of a link");
        if (IsRepeated) return;
        if (_isLater) throw new InvalidOperationException($"Page {_pageIndex + 1} is already sent, so it cannot get another link.");

        var annotation = new PdfDictionary
        {
            ["Type"] = new PdfName("Annot"),
            ["Subtype"] = new PdfName("Link"),
            ["Rect"] = new PdfArray(new PdfReal(x), new PdfReal(_height - y - height), new PdfReal(x + width), new PdfReal(_height - y)),
            ["Border"] = new PdfArray(new PdfInteger(0), new PdfInteger(0), new PdfInteger(0)),
            ["F"] = new PdfInteger(PrintFlag),
            ["Contents"] = PdfString.FromText(description),
        };
        target.AddTo(annotation);
        if (target is LinkTarget.Place place) _document.UseDestination(place.Name, _pageIndex);
        var reference = _document.ReserveObject();
        _links.Add(new(reference, link, annotation));
        link.AddAnnotation(_pageIndex, reference);
    }

    /// <summary>Gives a place on this page a name, so that links and bookmarks can lead there. Does nothing for repeated content.</summary>
    /// <param name="name">The name. Each can only be given once in a document.</param>
    /// <param name="y">What is at the top of the window after the jump.</param>
    public void AddDestination(string name, double y)
    {
        CheckNotFinished();
        CheckPlace(0, y);
        if (!IsRepeated) _document.AddDestination(name, _pageIndex, _height - y);
    }

    private void CheckDocument(StructureElement element)
    {
        if (!element.IsInSameDocumentAs(_document.Root))
            throw new ArgumentException("This element belongs to another document. Add it with AddChild on an element of the document that this page belongs to.", nameof(element));
    }

    private void BeginContent(StructureElement element)
    {
        if (_isLater) throw new InvalidOperationException($"Page {_pageIndex + 1} is already sent, so only decoration can be drawn there. This is content with a meaning.");
        var id = _contentOwners.Count;
        _content.WriteName(element.Tag);
        _content.WriteToken("<<"u8);
        _content.WriteName("MCID");
        _content.WriteInteger(id);
        _content.WriteToken(">>"u8);
        Operator("BDC"u8);
        _contentOwners.Add(element);
        element.AddContent(_pageIndex, id);
    }

    /// <summary>Ends what <see cref="BeginContent"/> or <see cref="BeginDecoration"/> began.</summary>
    private void End()
    {
        if (!_isLater) Operator("EMC"u8);
    }

    private void BeginDecoration()
    {
        if (_isLater) return;
        _content.WriteName("Artifact");
        if (Decoration == DecorationKind.Layout)
        {
            Operator("BMC"u8);
            return;
        }
        _content.WriteBytes(Decoration == DecorationKind.Header ? "<</Type/Pagination/Subtype/Header>>"u8 : "<</Type/Pagination/Subtype/Footer>>"u8);
        Operator("BDC"u8);
    }

    private void CheckNotFinished()
    {
        if (IsFinished) throw new InvalidOperationException("This page is finished, because a later page was started or the document was completed. Draw on the current page.");
    }

    private static void CheckPlace(double x, double y)
    {
        if (!double.IsFinite(x)) throw new ArgumentOutOfRangeException(nameof(x), x, "A position must be a finite number of points.");
        if (!double.IsFinite(y)) throw new ArgumentOutOfRangeException(nameof(y), y, "A position must be a finite number of points.");
    }

    private static void CheckSize(double size, string name, bool mayBeZero = false)
    {
        if (!(double.IsFinite(size) && (size > 0 || mayBeZero && size == 0)))
            throw new ArgumentOutOfRangeException(name, size, $"A size must be a finite number of points {(mayBeZero ? "that is not negative" : "above 0")}.");
    }

    private readonly record struct PreparedText(string FontName, EmbeddedFont Font, ShapedRun Run);

    /// <summary>Does everything that can fail, so that an error never leaves half a drawing on the page.</summary>
    private PreparedText Prepare(double x, double y, double size, ShapedRun run)
    {
        CheckPlace(x, y);
        CheckSize(size, nameof(size));
        var (name, font) = _document.FindFont(run.Font);
        font.Use(run);
        _fonts[name] = font.Reference;
        return new(name, font, run);
    }

    private void WriteText(double x, double y, double size, RgbColor color, PreparedText text)
    {
        Operator("BT"u8);
        SetColor(color);
        _content.WriteName(text.FontName);
        Operator("Tf"u8, size);
        Operator("Td"u8, x, _height - y);
        GlyphWriter.Write(_content, text.Font, text.Run, size);
        Operator("ET"u8);
    }

    private void SetColor(RgbColor color) => Operator("rg"u8, color.R / 255.0, color.G / 255.0, color.B / 255.0);

    private void Operator(ReadOnlySpan<byte> name, params ReadOnlySpan<double> numbers)
    {
        foreach (var number in numbers) _content.WriteReal(number);
        _content.WriteOperator(name);
    }
}
