using System.Globalization;
using Folikon.Core.Documents;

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
            return new(new ParagraphFragment(_shared, lines, space.Width), null);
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
        return new(new ParagraphFragment(_shared, lines.GetRange(0, placed), space.Width),
            new ParagraphBlock(_shared, lines[placed].Start) { KeepsWithNext = KeepsWithNext, SpaceAfter = SpaceAfter });
    }

    public override void AddStructure(StructureElement parent) => _shared.AddStructure(parent);

    /// <summary>What the parts of a paragraph on several pages have in common.</summary>
    internal sealed class Shared(IReadOnlyList<Inline> content, HorizontalAlignment alignment, int headingLevel, Wrapping wrapping, StructureType type)
    {
        private const int MaxShortText = 40;

        private readonly bool _dependsOnPage = content.Any(i => i is not TextInline), _showsPageCount = content.Any(i => i is PageCountInline);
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
            var languages = content.Select(i => IsSame(i.Style.Language, parent.EffectiveLanguage) ? null : i.Style.Language).ToList();
            if (languages.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1)
            {
                paragraph.Language = languages[0];
                _elements = [.. content.Select(_ => paragraph)];
                return;
            }
            // With several languages, each part gets an element. This also fixes the order in which they are read.
            _elements = [.. languages.Select(language =>
            {
                var span = paragraph.AddChild(StructureType.Span);
                span.Language = language;
                return span;
            })];

            static bool IsSame(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
        }

        public StructureElement? ElementOf(int piece) => _elements?[piece];
    }
}

/// <summary>Some lines of a paragraph.</summary>
internal sealed class ParagraphFragment(ParagraphBlock.Shared paragraph, IReadOnlyList<TextLine> lines, double width) : Fragment
{
    public IReadOnlyList<TextLine> Lines => lines;

    public override double Height { get; } = lines.Sum(l => l.Height);

    public override double? FirstBaseline => lines.Count > 0 ? lines[0].Baseline : null;

    public override void Draw(PageCanvas page, double x, double y)
    {
        foreach (var line in lines)
        {
            var left = x + paragraph.Alignment.OffsetIn(width - line.VisibleWidth);
            foreach (var segment in line.Segments)
            {
                if (paragraph.ElementOf(segment.Piece) is { } element)
                    page.DrawText(element, left + segment.X, y + line.Baseline, segment.Style.Size, segment.Style.Color, segment.Run);
                else page.DrawDecorationText(left + segment.X, y + line.Baseline, segment.Style.Size, segment.Style.Color, segment.Run);
            }
            y += line.Height;
        }
    }
}
