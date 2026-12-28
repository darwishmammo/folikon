using Folikon.Core.Objects;

namespace Folikon.Core.Documents;

/// <summary>What a piece of content is. Screen readers use this to read and navigate a document.</summary>
internal enum StructureType
{
    Document, Heading1, Heading2, Heading3, Heading4, Heading5, Heading6, Paragraph,

    /// <summary>Part of a line, for example in another language.</summary>
    Span,

    /// <summary>Elements that are read together, such as one of several columns.</summary>
    Group,

    Table, TableHead, TableBody, TableFoot, TableRow, HeaderCell, Cell,

    /// <summary>A list contains items. Each has a label, such as a number or a dot, and a body.</summary>
    List, ListItem, Label, ListBody,

    /// <summary>A table of contents. Each of its items has a reference with a link to what it names.</summary>
    Contents, ContentsItem, Reference,

    /// <summary>Text that leads somewhere. Without any <see cref="PageCanvas.AddLink"/>, it ends up as a <see cref="Span"/>.</summary>
    Link,

    /// <summary>A picture. It needs a <see cref="StructureElement.Description"/>.</summary>
    Figure,
}

/// <summary>What a header cell is the header of.</summary>
internal enum HeaderScope { Column, Row }

/// <summary>What the labels of a list are, by the names of the PDF standard.</summary>
internal enum ListNumbering { None, Disc, Decimal, LowerAlpha, LowerRoman }

/// <summary>Part of a document's logical structure. Its content is read in the order it was added.</summary>
internal sealed class StructureElement
{
    // A long table has hundreds of thousands of elements, and most of them contain one thing.
    private readonly List<Item> _items = new(1);
    private readonly HeadingOrder _added;
    private readonly StructureElement? _parent;
    private readonly string _documentLanguage;

    private StructureElement(StructureType type, HeadingOrder added, StructureElement? parent, string documentLanguage) =>
        (Type, _added, _parent, _documentLanguage) = (type, added, parent, documentLanguage);

    /// <summary>An element inside this one, or marked content on a page, or the area of a link on a page.</summary>
    internal readonly record struct Item(StructureElement? Child, int Page, int ContentId, PdfReference? Annotation = null);

    public StructureType Type { get; }

    internal IReadOnlyList<Item> Items => _items;

    /// <summary>A BCP 47 code, if the language differs from the surrounding text.</summary>
    public string? Language
    {
        get;
        set => field = value is null || DocumentProperties.IsLanguageCode(value) ? value : throw DocumentProperties.WrongLanguage(value);
    }

    /// <summary>The language of text in this element, which can come from an element around it or from the document.</summary>
    internal string EffectiveLanguage => Language ?? _parent?.EffectiveLanguage ?? _documentLanguage;

    /// <summary>What a picture shows, for people who cannot see it.</summary>
    public string? Description { get; set; }

    /// <summary>How many columns and rows a table cell covers.</summary>
    public int ColumnSpan { get; set; } = 1;

    /// <inheritdoc cref="ColumnSpan"/>
    public int RowSpan { get; set; } = 1;

    public HeaderScope Scope { get; set; }

    /// <summary>What the labels of a list look like. Screen readers use it to say whether the order matters.</summary>
    public ListNumbering Numbering { get; set; }

    /// <summary>Where a picture is on its page, in PDF coordinates: left, bottom, right, top.</summary>
    internal (double Left, double Bottom, double Right, double Top)? Bounds { get; set; }

    /// <summary>True if nothing was drawn for this element or the ones inside it.</summary>
    internal bool IsEmpty => _items.All(i => i.Child is { IsEmpty: true });

    /// <summary>
    /// Empty elements are not written to the file. Rows and cells of a table are: without them the
    /// other cells would seem to belong to the wrong columns. PDF/UA also wants a body in every table,
    /// and in every item of a list.
    /// </summary>
    internal bool IsLeftOut => IsEmpty && Type switch
    {
        StructureType.TableRow or StructureType.HeaderCell or StructureType.Cell or StructureType.TableBody or StructureType.ListBody => false,
        StructureType.TableHead or StructureType.TableFoot => _items.Count == 0,
        _ => true,
    };

    /// <summary>True if both elements were made for the same document.</summary>
    internal bool IsInSameDocumentAs(StructureElement other) => ReferenceEquals(_added, other._added);

    internal static StructureElement NewDocument(string language = "") => new(StructureType.Document, new(), null, language);

    /// <summary>Adds an element at the end of this one. A heading that skips a level is refused.</summary>
    public StructureElement AddChild(StructureType type)
    {
        // Checked right away, because the error then points to the heading and nothing has been sent yet.
        _added.Add(type);
        var child = new StructureElement(type, _added, this, _documentLanguage);
        _items.Add(new(child, 0, 0));
        return child;
    }

    internal void AddContent(int page, int contentId) => _items.Add(new(null, page, contentId));

    internal void AddAnnotation(int page, PdfReference annotation) => _items.Add(new(null, page, 0, annotation));

    /// <summary>Checks everything that ends up in the file, in the order it is read.</summary>
    internal void Check() => Check(new());

    private void Check(HeadingOrder read)
    {
        if (IsEmpty) return;
        read.Add(Type);
        if (Type == StructureType.Figure) CheckDescription();
        foreach (var item in _items) item.Child?.Check(read);
    }

    private void CheckDescription()
    {
        var page = _items.Where(i => i.Child is null).Select(i => i.Page + 1).FirstOrDefault(1);
        if (string.IsNullOrWhiteSpace(Description))
            throw new DocumentException($"The picture on page {page} has no description, so people who cannot see it would miss it. Say what it shows, or mark it as decoration.");
        if (PdfString.SizeOf(Description) > PdfString.MaxSize)
            throw new DocumentException($"The description of the picture on page {page} is too long: {Description.Length} characters. The archiving standard allows 32,767 bytes. Use a shorter description, and put long explanations into the text.");
    }

    /// <summary>What programs need to know about a table cell, a list or a picture, or null if there is nothing to say.</summary>
    internal PdfDictionary? Attributes()
    {
        if (Type == StructureType.List) return new PdfDictionary { ["O"] = new PdfName("List"), ["ListNumbering"] = new PdfName(Numbering.ToString()) };
        if (Type == StructureType.Figure && Bounds is { } b)
        {
            return new PdfDictionary
            {
                ["O"] = new PdfName("Layout"),
                ["Placement"] = new PdfName("Block"),
                ["BBox"] = new PdfArray(new PdfReal(b.Left), new PdfReal(b.Bottom), new PdfReal(b.Right), new PdfReal(b.Top)),
            };
        }
        if (Type is not (StructureType.HeaderCell or StructureType.Cell)) return null;
        var attributes = new PdfDictionary { ["O"] = new PdfName("Table") };
        if (Type == StructureType.HeaderCell) attributes["Scope"] = new PdfName(Scope == HeaderScope.Row ? "Row" : "Column");
        if (ColumnSpan != 1) attributes["ColSpan"] = new PdfInteger(ColumnSpan);
        if (RowSpan != 1) attributes["RowSpan"] = new PdfInteger(RowSpan);
        return attributes.Keys.Count() > 1 ? attributes : null;
    }

    internal string Tag => Type switch
    {
        StructureType.Document => "Document",
        StructureType.Paragraph => "P",
        StructureType.Span => "Span",
        StructureType.Group => "Div",
        StructureType.Table => "Table",
        StructureType.TableHead => "THead",
        StructureType.TableBody => "TBody",
        StructureType.TableFoot => "TFoot",
        StructureType.TableRow => "TR",
        StructureType.HeaderCell => "TH",
        StructureType.Cell => "TD",
        StructureType.List => "L",
        StructureType.ListItem => "LI",
        StructureType.Label => "Lbl",
        StructureType.ListBody => "LBody",
        StructureType.Contents => "TOC",
        StructureType.ContentsItem => "TOCI",
        StructureType.Reference => "Reference",
        // The font may show nothing for a text, and then there is no area that anybody could click on.
        StructureType.Link => IsEmpty || _items.Exists(i => i.Annotation is not null) ? "Link" : "Span",
        StructureType.Figure => "Figure",
        _ => $"H{HeadingOrder.LevelOf(Type)}",
    };
}

/// <summary>
/// Checks that headings start at level 1 and never skip a level on the way down. PDF/UA requires
/// this, because people who use a screen reader find their way by the headings.
/// </summary>
internal sealed class HeadingOrder
{
    private int _level;

    /// <summary>1 to 6, or 0 for anything that is not a heading.</summary>
    public static int LevelOf(StructureType type) =>
        type is >= StructureType.Heading1 and <= StructureType.Heading6 ? type - StructureType.Heading1 + 1 : 0;

    public void Add(StructureType type)
    {
        var level = LevelOf(type);
        if (level == 0) return;
        if (level > _level + 1)
        {
            throw new DocumentException(_level == 0
                ? $"The first heading with text must have level 1, but this one has level {level}. Start with a level 1 heading, such as the document's title."
                : $"A heading of level {level} cannot follow a heading of level {_level}, because that skips a level. Use level {_level + 1} instead, or add the missing heading in between.");
        }
        _level = level;
    }
}
