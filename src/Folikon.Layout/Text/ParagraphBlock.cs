using System.Globalization;
using System.Text;
using Folikon.Core.Documents;
using Folikon.Core.Objects;

namespace Folikon.Layout.Text;

/// <summary>A paragraph or heading, in one or more styles. If it continues on another page, at least two lines are on each.</summary>
internal sealed class ParagraphBlock : Block
{
    private const int MinLines = 2;

    private readonly Shared _shared;
    private readonly int _start;

    /// <param name="content">The text. If all of it is empty, the paragraph takes no space.</param>
    /// <param name="alignment">Where lines are if they are shorter than the paragraph is wide.</param>
    /// <param name="headingLevel">1 to 6, or 0 for ordinary text.</param>
    /// <param name="wrapping">Where lines may end.</param>
    /// <param name="type">What it is if it is not a heading.</param>
    public ParagraphBlock(IReadOnlyList<Inline> content, HorizontalAlignment alignment, int headingLevel = 0, Wrapping wrapping = Wrapping.Anywhere, StructureType type = StructureType.Paragraph)
        : this(new Shared(content, alignment, headingLevel, wrapping, type), 0) { }

    private ParagraphBlock(Shared shared, int start) => (_shared, _start) = (shared, start);

    /// <summary>Set if something can lead here.</summary>
    public Anchor? Anchor { get; init; }

    /// <summary>Set for paragraphs that introduce the next block. Headings always do.</summary>
    public bool KeepsWithNext { get; init; }

    public override bool StaysWithNext => KeepsWithNext || _shared.HeadingLevel > 0;

    public override string Description => $"the {(_shared.HeadingLevel > 0 ? "heading" : "paragraph")} \"{_shared.ShortText}\"";

    public override WidthNeeds MeasureWidth(LayoutContext context) => _shared.IsEmpty ? default : _shared.BuilderFor(context).MeasureWidth();

    public override Placement Place(Space space, LayoutContext context)
    {
        if (_shared.IsEmpty) return new(new ParagraphFragment(_shared, [], space.Width), null);

        var lines = _shared.LinesFor(space.Width, _start, context);
        var fitting = 0;
        for (var height = 0.0; fitting < lines.Count && space.HasRoomFor(height + lines[fitting].Height); fitting++) height += lines[fitting].Height;
        if (fitting == lines.Count)
        {
            _shared.Finished(context);
            return new(new ParagraphFragment(_shared, lines, space.Width, _start == 0 ? Anchor : null), null);
        }

        if (fitting == 0 && space.IsFresh)
            throw new DocumentException(string.Create(CultureInfo.InvariantCulture,
                $"There is no room for {Description}. One line is {lines[0].Height:0.#} points high, but its place has only {space.Height:0.#} points. Use smaller text, or make more room on the page."));
        var placed = Math.Min(fitting, lines.Count - MinLines);
        if (placed < MinLines)
        {
            if (!space.IsFresh) return new(null, this);
            placed = Math.Max(1, placed);
        }
        return new(new ParagraphFragment(_shared, lines.GetRange(0, placed), space.Width, _start == 0 ? Anchor : null),
            new ParagraphBlock(_shared, lines[placed].Start) { KeepsWithNext = KeepsWithNext, SpaceAfter = SpaceAfter });
    }

    public override void AddStructure(StructureElement parent) => _shared.AddStructure(parent);

    /// <summary>What the parts of a paragraph on several pages have in common.</summary>
    internal sealed class Shared(IReadOnlyList<Inline> content, HorizontalAlignment alignment, int headingLevel, Wrapping wrapping, StructureType type)
    {
        private const int MaxShortText = 40, MaxDescription = 1000;

        private readonly bool _dependsOnPage = content.Any(i => i is not TextInline), _showsPageCount = content.Any(i => i is PageCountInline);

        /// <summary>For each part, or null if there are no links at all, as in nearly all paragraphs.</summary>
        private readonly Link?[]? _links = content.Any(i => i.Link is not null) ? FindLinks(content) : null;
        private StructureElement[]? _elements;
        private LineBuilder? _builder;
        private List<TextLine>? _lines;
        private (double Width, int PageNumber, int PageCount) _linesAreFor;
        private bool? _isKept;

        public HorizontalAlignment Alignment => alignment;
        public int HeadingLevel => headingLevel;
        public bool IsEmpty { get; } = content.All(i => i is TextInline text && string.IsNullOrWhiteSpace(text.Text));

        public string ShortText
        {
            get
            {
                var text = string.Concat(content.Select(i => (i as TextInline)?.Text ?? "#")).ReplaceLineEndings(" ").Trim();
                return text.Length > MaxShortText ? text[..MaxShortText] + "…" : text;
            }
        }

        public LineBuilder BuilderFor(LayoutContext context)
        {
            if (_builder is null || _dependsOnPage) _builder = new LineBuilder(content, wrapping, context);
            return _builder;
        }

        /// <summary>The lines from a place in the text. Their number is only known for a given width.</summary>
        public List<TextLine> LinesFor(double width, int start, LayoutContext context)
        {
            var place = (width, _dependsOnPage ? context.PageNumber : 0, _dependsOnPage && _showsPageCount ? context.NeedPageCount() : 0);
            if (_lines is null || _linesAreFor != place) (_lines, _linesAreFor) = (BuilderFor(context).Build(width, 0), place);
            if (start == 0) return _lines;
            var first = _lines.FindIndex(l => l.Start == start);
            // The page before had another width, so the lines are different from here on.
            return first == 0 ? _lines : first > 0 ? _lines.GetRange(first, _lines.Count - first) : BuilderFor(context).Build(width, start);
        }

        /// <summary>Called when the last line is placed. The lines are needed again if the pages were only counted.</summary>
        public void Finished(LayoutContext context)
        {
            _isKept ??= !_dependsOnPage && context.MayKeep(_builder?.Length ?? 0);
            if (_isKept == false) (_builder, _lines) = (null, null);
        }

        public void AddStructure(StructureElement parent)
        {
            if (IsEmpty) return;
            var paragraph = parent.AddChild(headingLevel > 0 ? StructureType.Heading1 + headingLevel - 1 : type);
            if (_links is null && (content.Count == 1 || LanguagesOf(0, content.Count).Skip(1).FirstOrDefault() is null))
            {
                _elements = new StructureElement[content.Count];
                Use(paragraph, 0, content.Count);
                return;
            }
            // With several languages or links, each part gets an element. This also fixes the order in which they are read.
            _elements = new StructureElement[content.Count];
            for (var start = 0; start < content.Count;)
            {
                var (link, end) = (LinkOf(start), start + 1);
                while (link is not null && end < content.Count && LinkOf(end) == link) end++;
                var element = paragraph.AddChild(link is null ? StructureType.Span : StructureType.Link);
                if (link is not null) link.Element = element;
                if (LanguagesOf(start, end).Count() == 1) Use(element, start, end);
                else for (var i = start; i < end; i++) Use(element.AddChild(StructureType.Span), i, i + 1);
                start = end;
            }

            IEnumerable<string> LanguagesOf(int start, int end) => content.Skip(start).Take(end - start).Select(i => i.Style.Language).Distinct(StringComparer.OrdinalIgnoreCase);

            void Use(StructureElement element, int start, int end)
            {
                var language = content[start].Style.Language;
                if (!language.Equals(element.EffectiveLanguage, StringComparison.OrdinalIgnoreCase)) element.Language = language;
                Array.Fill(_elements!, element, start, end - start);
            }
        }

        /// <summary>The element of a part, or null in headers and footers, which screen readers skip.</summary>
        public StructureElement? ElementOf(int piece) => _elements?[piece];

        public Link? LinkOf(int piece) => _links?[piece];

        /// <summary>Parts without anything to see lead nowhere: an area that nobody sees would only be in the way.</summary>
        private static Link?[]? FindLinks(IReadOnlyList<Inline> content)
        {
            var links = new Link?[content.Count];
            for (var start = 0; start < content.Count;)
            {
                var (link, end) = (content[start].Link, start + 1);
                while (end < content.Count && content[end].Link == link) end++;
                if (link is not null)
                {
                    var text = new StringBuilder();
                    foreach (var part in content.Skip(start).Take(end - start)) text.Append(part is TextInline t ? t.Text : "#");
                    // One space between words, however the text is written.
                    var plain = string.Join(' ', text.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                    if (plain.Any(IsVisible))
                        Array.Fill(links, new Link(link.Target, link.Description ?? PdfString.Shorten(plain, MaxDescription)), start, end - start);
                }
                start = end;
            }
            return Array.Exists(links, l => l is not null) ? links : null;

            static bool IsVisible(char c) => char.GetUnicodeCategory(c) is not (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.SpaceSeparator);
        }
    }

    /// <summary>Some parts of a paragraph that lead to the same place.</summary>
    internal sealed class Link(LinkTarget target, string description)
    {
        public LinkTarget Target => target;
        public string Description => description;
        public StructureElement? Element { get; set; }
    }
}

/// <summary>Some lines of a paragraph.</summary>
/// <param name="paragraph">What they have in common with the other lines.</param>
/// <param name="lines">The lines.</param>
/// <param name="width">The width of the paragraph.</param>
/// <param name="anchor">What the paragraph is as a place, if these are its first lines.</param>
internal sealed class ParagraphFragment(ParagraphBlock.Shared paragraph, IReadOnlyList<TextLine> lines, double width, Anchor? anchor = null) : Fragment
{
    /// <summary>Where underlines are and how thick they are, as multiples of the text size.</summary>
    private const double UnderlineDistance = 0.1, UnderlineThickness = 0.05;

    public IReadOnlyList<TextLine> Lines => lines;

    public override double Height { get; } = lines.Sum(l => l.Height);

    public override double? FirstBaseline => lines.Count > 0 ? lines[0].Baseline : null;

    public override Anchor? Anchor => lines.Count > 0 ? anchor : null;

    public override void Draw(PageCanvas page, double x, double y)
    {
        if (Anchor?.Destination is { } destination && paragraph.ElementOf(0) is not null) page.AddDestination(destination, y);
        foreach (var line in lines)
        {
            DrawLine(page, line, x + paragraph.Alignment.OffsetIn(width - line.VisibleWidth), y);
            y += line.Height;
        }
    }

    private void DrawLine(PageCanvas page, TextLine line, double left, double y)
    {
        ParagraphBlock.Link? link = null;
        double linkStart = 0, linkEnd = 0;
        foreach (var segment in line.Segments)
        {
            // Spaces at the end of a line belong to no link and have no underline.
            var end = Math.Min(segment.X + segment.Width, line.VisibleWidth);
            if (paragraph.LinkOf(segment.Piece) is var next && next != link)
            {
                FinishLink();
                (link, linkStart) = (next, segment.X);
            }
            linkEnd = end;

            var (style, baseline) = (segment.Style, y + line.Baseline);
            if (paragraph.ElementOf(segment.Piece) is { } element) page.DrawText(element, left + segment.X, baseline, style.Size, style.Color, segment.Run);
            else page.DrawDecorationText(left + segment.X, baseline, style.Size, style.Color, segment.Run);
            if (link is not null && style.IsUnderlined && end > segment.X)
                page.FillDecoration(left + segment.X, baseline + UnderlineDistance * style.Size, end - segment.X, UnderlineThickness * style.Size, style.Color);
        }
        FinishLink();

        void FinishLink()
        {
            if (link?.Element is { } element && linkEnd > linkStart) page.AddLink(element, link.Target, link.Description, left + linkStart, y, linkEnd - linkStart, line.Height);
        }
    }
}
