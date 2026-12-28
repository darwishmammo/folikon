using System.Globalization;
using Folikon.Core.Documents;
using Folikon.Core.Objects;
using Folikon.Layout.Text;

namespace Folikon.Layout.Blocks;

/// <summary>How a table of contents looks. Sizes are in points.</summary>
internal sealed record ContentsStyle
{
    /// <summary>The deepest level of headings that is listed.</summary>
    public required int Levels { get; init; }

    public required TextStyle Text { get; init; }

    /// <summary>The dots between title and number, or null for none.</summary>
    public TextStyle? Dots { get; init; }

    /// <summary>Whether the outermost level is bold, or null if that depends on whether there are others.</summary>
    public bool? IsFirstLevelBold { get; init; }

    /// <summary>The space between entries.</summary>
    public double Spacing { get; init; }

    /// <summary>The space above an entry of the outermost level, if there are others.</summary>
    public double GroupSpacing { get; init; }
}

/// <summary>
/// Lists the headings that follow, with their pages. These are only known after the whole document was laid out once,
/// so every number gets the same room: then it does not matter for the layout what the numbers are.
/// </summary>
/// <param name="headings">All headings of the document. The list may still grow until the document is laid out.</param>
/// <param name="first">The first heading after the contents. If there is none, those before it are listed.</param>
/// <param name="hasTitle">True if the last heading before the contents is their title, which is not listed.</param>
/// <param name="style">How it looks.</param>
internal sealed class ContentsBlock(IReadOnlyList<Anchor> headings, int first, bool hasTitle, ContentsStyle style) : Block
{
    private StackBlock? _entries;

    public override string Description => "the table of contents";

    private StackBlock Entries => _entries ??= CreateEntries();

    public override Placement Place(Space space, LayoutContext context)
    {
        var placement = Entries.Place(space, context);
        return placement.Part is null ? new(null, this) : placement;
    }

    public override WidthNeeds MeasureWidth(LayoutContext context) => Entries.MeasureWidth(context);

    public override void AddStructure(StructureElement parent) => Entries.AddStructure(parent.AddChild(StructureType.Contents));

    private StackBlock CreateEntries()
    {
        var isAtEnd = headings.Count == first;
        var listed = (isAtEnd ? headings.Take(hasTitle ? first - 1 : first) : headings.Skip(first)).Where(h => h.HeadingLevel <= style.Levels).ToList();
        if (listed.Count == 0)
        {
            throw new DocumentException($"The table of contents is empty, because {(isAtEnd ? "the document has no other heading" : "no heading")} of level 1{(style.Levels > 1 ? $" to {style.Levels}" : "")}{(isAtEnd ? "" : " comes after it")}. Add some, for example doc.Heading(\"Summary\"), or leave the contents out.");
        }
        var outermost = listed.Min(h => h.HeadingLevel);
        var hasLevels = listed.Exists(h => h.HeadingLevel > outermost);
        var (usual, bold) = (style.Text, style.Text with { Bold = true });
        var isBold = style.IsFirstLevelBold ?? hasLevels;
        var numbers = new NumberColumn(isBold ? [bold, usual] : [usual]);
        return new([.. listed.Select((heading, i) =>
        {
            var isOutermost = heading.HeadingLevel == outermost;
            var text = isOutermost && isBold ? bold : usual;
            var title = new ParagraphBlock([new TextInline(heading.Text, heading.Language is { } language ? text with { Language = language } : text)], HorizontalAlignment.Left, type: StructureType.Span);
            return new Entry(new(heading, text, style.Dots, numbers, Entry.IndentPerLevel * style.Text.Size * (heading.HeadingLevel - outermost)), title)
            {
                SpaceBefore = isOutermost && hasLevels ? style.GroupSpacing : 0,
                SpaceAfter = i == listed.Count - 1 ? SpaceAfter : style.Spacing,
                HasLowerLevel = i + 1 < listed.Count && listed[i + 1].HeadingLevel > heading.HeadingLevel,
            };
        })]);
    }

    /// <summary>The place for the numbers at the right edge.</summary>
    private sealed class NumberColumn(IReadOnlyList<TextStyle> styles)
    {
        private (int Digits, double Width) _known;

        public double Width(LayoutContext context)
        {
            var digits = context.UsePageDigits();
            if (_known.Digits != digits) _known = (digits, digits * styles.Max(s => Enumerable.Range(0, 10).Max(d => WidthOf(context.Shape(d.ToString(CultureInfo.InvariantCulture), s), s))));
            return _known.Width;
        }
    }

    /// <summary>What the parts of an entry have in common, if it continues on another page.</summary>
    private sealed class Origin(Anchor heading, TextStyle style, TextStyle? dots, NumberColumn numbers, double indent)
    {
        public Anchor Heading => heading;
        public TextStyle Style => style;
        public TextStyle? Dots => dots;
        public NumberColumn Numbers => numbers;
        public double Indent => indent;
        public StructureElement? Link { get; set; }

        /// <summary>The smallest distance between title, dots and number.</summary>
        public double Gap => 0.5 * style.Size;
    }

    private sealed class Entry(Origin origin, ParagraphBlock title) : Block
    {
        /// <summary>As a multiple of the text size.</summary>
        public const double IndentPerLevel = 1.5;

        /// <summary>True if the next entry belongs to this one.</summary>
        public bool HasLowerLevel { get; init; }

        public override bool StaysWithNext => HasLowerLevel;

        public override string Description => $"the entry \"{origin.Heading.Text}\" of the table of contents";

        public override Placement Place(Space space, LayoutContext context)
        {
            var numberWidth = origin.Numbers.Width(context);
            var (part, rest) = title.Place(space with { Width = Math.Max(0, space.Width - origin.Indent - numberWidth - origin.Gap) }, context);
            if (part is null || rest is not null && !space.IsFresh) return new(null, this);
            int? number = rest is null ? context.NeedPageOf(origin.Heading) : null;
            return new(new EntryFragment(origin, (ParagraphFragment)part, number, space.Width, numberWidth, context), rest is null ? null : new Entry(origin, (ParagraphBlock)rest) { SpaceAfter = SpaceAfter });
        }

        public override WidthNeeds MeasureWidth(LayoutContext context)
        {
            var (needs, extra) = (title.MeasureWidth(context), origin.Indent + origin.Gap + origin.Numbers.Width(context));
            return new(needs.Least + extra, needs.Comfortable + extra, needs.Full + extra);
        }

        public override void AddStructure(StructureElement parent)
        {
            origin.Link = parent.AddChild(StructureType.ContentsItem).AddChild(StructureType.Reference).AddChild(StructureType.Link);
            title.AddStructure(origin.Link);
        }
    }

    private sealed class EntryFragment(Origin origin, ParagraphFragment title, int? number, double width, double numberWidth, LayoutContext context) : Fragment
    {
        /// <summary>With less room, dots look like a mistake.</summary>
        private const double LeastRoomForDots = 10;

        private const int MaxDescription = 1000;

        public override double Height => title.Height;

        public override double? FirstBaseline => title.FirstBaseline;

        public override void Draw(PageCanvas page, double x, double y)
        {
            title.Draw(page, x + origin.Indent, y);
            if (number is { } n)
            {
                var last = title.Lines[^1];
                var baseline = y + title.Height - last.Height + last.Baseline;
                DrawDots(page, x + origin.Indent + last.VisibleWidth + origin.Gap, x + width - numberWidth - origin.Gap, baseline);
                DrawNumber(page, n.ToString(CultureInfo.InvariantCulture), x + width, baseline);
            }
            if (origin is { Link: { } link, Heading: { Destination: { } destination, Text: var text } })
            {
                var description = PdfString.Shorten(text, MaxDescription) + (number is null ? "" : string.Create(CultureInfo.InvariantCulture, $", {number}"));
                page.AddLink(link, new LinkTarget.Place(destination), description, x + origin.Indent, y, width - origin.Indent, Height);
            }
        }

        /// <summary>All rows of dots end at the same place, so that the dots stand below each other.</summary>
        private void DrawDots(PageCanvas page, double left, double right, double baseline)
        {
            if (origin.Dots is not { } style || right - left < LeastRoomForDots) return;
            var (dot, space) = (WidthOf(context.Shape(".", style), style), WidthOf(context.Shape(" ", style), style));
            var count = (int)((right - left + space) / (dot + space));
            foreach (var run in context.Shape(string.Join(' ', Enumerable.Repeat('.', count)), style))
                page.DrawDecorationText(right - WidthOf([run], style), baseline, style.Size, style.Color, run);
        }

        private void DrawNumber(PageCanvas page, string text, double right, double baseline)
        {
            var (style, runs) = (origin.Style, context.Shape(text, origin.Style));
            var x = right - WidthOf(runs, style);
            foreach (var run in runs)
            {
                if (origin.Link is { } link) page.DrawText(link, x, baseline, style.Size, style.Color, run);
                else page.DrawDecorationText(x, baseline, style.Size, style.Color, run);
                x += WidthOf([run], style);
            }
        }
    }

    private static double WidthOf(IReadOnlyList<Core.Text.ShapedRun> runs, TextStyle style) => runs.Sum(r => r.Glyphs.Sum(g => g.AdvanceX) * style.Size / r.Font.UnitsPerEm);
}
