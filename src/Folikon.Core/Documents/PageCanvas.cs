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
    private readonly SortedDictionary<string, PdfReference> _fonts = new(StringComparer.Ordinal), _images = new(StringComparer.Ordinal);
    private readonly List<StructureElement> _contentOwners = [];
    private readonly List<LinkArea> _links = [];
    private readonly double _height;
    private readonly int _pageIndex;

    internal PageCanvas(DocumentWriter document, int pageIndex, double width, double height) =>
        (_document, _pageIndex, Width, _height) = (document, pageIndex, width, height);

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

    internal PdfOutput Content { get; } = new();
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
        Operator("EMC");
    }

    /// <summary>Draws an image or a vector picture. Without a figure it is decoration, which screen readers skip.</summary>
    public void DrawImage(StructureElement? figure, IPicture picture, double x, double y, double width, double height)
    {
        if (figure is not null && figure.Type != StructureType.Figure)
            throw new ArgumentException("An image needs an element of the type Figure, or none if it is decoration.", nameof(figure));
        if (figure is not null) CheckDocument(figure);
        CheckNotFinished();
        CheckPlace(x, y);
        CheckSize(width, nameof(width));
        CheckSize(height, nameof(height));
        PdfReference reference;
        string name;
        if (picture is VectorPicture vector)
        {
            (name, reference, var hasTransparency) = _document.FindPicture(vector);
            HasTransparency |= hasTransparency;
        }
        else (name, reference) = _document.FindImage((RasterImage)picture);
        _images[name] = reference;

        double left = x, bottom = _height - y - height, right = x + width, top = _height - y;
        if (figure is null || IsRepeated) BeginDecoration();
        else
        {
            BeginContent(figure);
            figure.Bounds = (left, bottom, right, top);
        }
        // An image is a square with sides of 1, which this maps to its place: where its bottom right, top left and
        // bottom left corners go. Photos can be stored turned or mirrored.
        ((double X, double Y) across, (double X, double Y) up, (double X, double Y) origin) = ((picture as RasterImage)?.Jpeg?.Orientation ?? 1) switch
        {
            2 => ((left, bottom), (right, top), (right, bottom)),
            3 => ((left, top), (right, bottom), (right, top)),
            4 => ((right, top), (left, bottom), (left, top)),
            5 => ((right, bottom), (left, top), (right, top)),
            6 => ((left, bottom), (right, top), (left, top)),
            7 => ((left, top), (right, bottom), (left, bottom)),
            8 => ((right, top), (left, bottom), (right, bottom)),
            _ => ((right, bottom), (left, top), (left, bottom)),
        };
        Operator("q");
        Operator("cm", new PdfReal(across.X - origin.X), new PdfReal(across.Y - origin.Y), new PdfReal(up.X - origin.X), new PdfReal(up.Y - origin.Y),
            new PdfReal(origin.X), new PdfReal(origin.Y));
        Operator("Do", new PdfName(name));
        Operator("Q");
        Operator("EMC");
    }

    /// <summary>Draws text that screen readers skip, such as page numbers.</summary>
    public void DrawDecorationText(double x, double y, double size, RgbColor color, ShapedRun run)
    {
        CheckNotFinished();
        var text = Prepare(x, y, size, run);
        BeginDecoration();
        WriteText(x, y, size, color, text);
        Operator("EMC");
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
        Operator("re", new PdfReal(x), new PdfReal(_height - y - height), new PdfReal(width), new PdfReal(height));
        Operator("f");
        Operator("EMC");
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
        var id = _contentOwners.Count;
        Operator("BDC", new PdfName(element.Tag), new PdfDictionary { ["MCID"] = new PdfInteger(id) });
        _contentOwners.Add(element);
        element.AddContent(_pageIndex, id);
    }

    private void BeginDecoration()
    {
        if (Decoration == DecorationKind.Layout) Operator("BMC", new PdfName("Artifact"));
        else Operator("BDC", new PdfName("Artifact"), new PdfDictionary { ["Type"] = new PdfName("Pagination"), ["Subtype"] = new PdfName(Decoration.ToString()) });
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

    private readonly record struct PreparedText(string FontName, FontFace Font, IReadOnlyList<EncodedCluster> Clusters);

    /// <summary>Does everything that can fail, so that an error never leaves half a drawing on the page.</summary>
    private PreparedText Prepare(double x, double y, double size, ShapedRun run)
    {
        CheckPlace(x, y);
        CheckSize(size, nameof(size));
        var (name, font) = _document.FindFont(run.Font);
        var clusters = font.Encode(run);
        _fonts[name] = font.Reference;
        return new(name, run.Font, clusters);
    }

    private void WriteText(double x, double y, double size, RgbColor color, PreparedText text)
    {
        Operator("BT");
        SetColor(color);
        Operator("Tf", new PdfName(text.FontName), new PdfReal(size));
        Operator("Td", new PdfReal(x), new PdfReal(_height - y));
        WriteGlyphs(text.Clusters, size, text.Font);
        Operator("ET");
    }

    private void WriteGlyphs(IReadOnlyList<EncodedCluster> clusters, double size, FontFace font)
    {
        // Positions in font units: where the viewer will draw next, and where the text really is.
        int viewer = 0, text = 0, rise = 0;
        PdfArray? line = null;

        foreach (var cluster in clusters)
        {
            if (cluster.ActualText is not null)
            {
                EndLine();
                Operator("BDC", new PdfName("Span"), new PdfDictionary { ["ActualText"] = PdfString.FromText(cluster.ActualText) });
            }
            foreach (var glyph in cluster.Glyphs)
            {
                if (glyph.OffsetY != rise)
                {
                    EndLine();
                    rise = glyph.OffsetY;
                    Operator("Ts", new PdfReal(rise * size / font.UnitsPerEm));
                }
                line ??= [];
                var target = text + glyph.OffsetX;
                if (target != viewer) line.Add(new PdfReal((viewer - target) * 1000.0 / font.UnitsPerEm));
                line.Add(PdfString.FromBytes([(byte)(glyph.GlyphId >> 8), (byte)glyph.GlyphId]));
                viewer = target + font.GetAdvance(glyph.GlyphId);
                text += glyph.AdvanceX;
            }
            if (cluster.ActualText is not null)
            {
                EndLine();
                Operator("EMC");
            }
        }
        EndLine();
        if (rise != 0) Operator("Ts", new PdfInteger(0));

        void EndLine()
        {
            if (line is not null) Operator("TJ", line);
            line = null;
        }
    }

    private void SetColor(RgbColor color) =>
        Operator("rg", new PdfReal(color.R / 255.0), new PdfReal(color.G / 255.0), new PdfReal(color.B / 255.0));

    private void Operator(string name, params ReadOnlySpan<PdfObject> operands)
    {
        foreach (var operand in operands) operand.WriteTo(Content);
        Content.WriteToken(name);
        Content.WriteAscii("\n");
    }
}
