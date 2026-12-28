using Folikon.Core.Documents;
using Folikon.Layout.Text;

namespace Folikon.Layout.Blocks;

/// <summary>One item of a list.</summary>
/// <param name="Content">What is next to the label.</param>
/// <param name="Label">A number, a dot or the like.</param>
internal sealed record ListItem(Block Content, IReadOnlyList<Inline> Label);

/// <summary>Items below each other. All labels end at the same place, and all contents begin at the same place.</summary>
internal sealed class ListBlock : Block
{
    /// <summary>The distances between the edge, the label and the content, as multiples of the text size.</summary>
    private const double Gap = 0.5, MinIndent = 1.5;

    private readonly ListNumbering _numbering;
    private readonly StackBlock _items;

    /// <param name="items">The items.</param>
    /// <param name="numbering">What the labels are, for screen readers.</param>
    /// <param name="textSize">The size of the text, which the distance between label and content follows.</param>
    /// <param name="itemSpacing">The space between two items.</param>
    public ListBlock(IReadOnlyList<ListItem> items, ListNumbering numbering, double textSize, double itemSpacing)
    {
        _numbering = numbering;
        List<ParagraphBlock> labels = [.. items.Select(i => new ParagraphBlock(i.Label, HorizontalAlignment.Right, wrapping: Wrapping.None, type: StructureType.Label))];
        var labelColumn = new LabelColumn(labels, Gap * textSize, MinIndent * textSize);
        _items = new([.. items.Select((item, i) => new Item(item.Content, labels[i], labelColumn, isStarted: false) { SpaceAfter = itemSpacing })]);
    }

    private ListBlock(StackBlock items, ListNumbering numbering) => (_items, _numbering) = (items, numbering);

    public override string Description => _items.Description;

    public override Placement Place(Space space, LayoutContext context)
    {
        var (part, rest) = _items.Place(space, context);
        return new(part, rest is null ? null : ReferenceEquals(rest, _items) ? this : new ListBlock((StackBlock)rest, _numbering) { SpaceAfter = SpaceAfter });
    }

    public override WidthNeeds MeasureWidth(LayoutContext context) => _items.MeasureWidth(context);

    public override void AddStructure(StructureElement parent)
    {
        var list = parent.AddChild(StructureType.List);
        list.Numbering = _numbering;
        _items.AddStructure(list);
    }

    /// <summary>The place for the labels, which is as wide as the widest of them.</summary>
    private sealed class LabelColumn(IReadOnlyList<ParagraphBlock> labels, double gap, double minIndent)
    {
        private double? _indent;

        /// <summary>Where the contents begin.</summary>
        public double Indent(LayoutContext context) => _indent ??= Math.Max(minIndent, labels.Max(l => l.MeasureWidth(context).Full) + gap);

        public double Width(LayoutContext context) => Indent(context) - gap;
    }

    private sealed class Item(Block content, ParagraphBlock label, LabelColumn labels, bool isStarted) : Block
    {
        public override bool StaysWithNext => content.StaysWithNext;

        public override string Description => $"the list item with {content.Description}";

        public override Placement Place(Space space, LayoutContext context)
        {
            var indent = labels.Indent(context);
            var room = space with { Width = Math.Max(0, space.Width - indent) };
            var (part, rest) = content.Place(room, context);
            if (isStarted) return part is null ? new(null, this) : new(new ItemFragment(null, 0, part, 0, indent), Rest(rest));

            // Something is only placed together with its label, which has to fit as well.
            var (labelPart, _) = label.Place(space with { Width = labels.Width(context) }, context);
            if (part is null || labelPart is null) return new(null, this);
            var (labelBaseline, baseline) = (labelPart.FirstBaseline ?? 0, part.FirstBaseline);
            var (labelTop, top) = (Math.Max(0, (baseline ?? labelBaseline) - labelBaseline), Math.Max(0, labelBaseline - (baseline ?? labelBaseline)));
            if (top > 0 && !space.HasRoomFor(top + part.Height))
            {
                (part, rest) = content.Place(room with { Height = space.Height - top }, context);
                if (part is null) return new(null, this);
            }
            var item = new ItemFragment(labelPart, labelTop, part, top, indent);
            if (!space.HasRoomFor(item.Height) && !space.IsFresh) return new(null, this);
            return new(item, Rest(rest));
        }

        public override WidthNeeds MeasureWidth(LayoutContext context)
        {
            var (indent, needs) = (labels.Indent(context), content.MeasureWidth(context));
            return new(indent + needs.Least, indent + needs.Comfortable, indent + needs.Full);
        }

        public override void AddStructure(StructureElement parent)
        {
            var item = parent.AddChild(StructureType.ListItem);
            label.AddStructure(item);
            content.AddStructure(item.AddChild(StructureType.ListBody));
        }

        private Item? Rest(Block? rest) => rest is null ? null : new(rest, label, labels, isStarted: true) { SpaceAfter = SpaceAfter };
    }

    private sealed class ItemFragment(Fragment? label, double labelTop, Fragment content, double top, double indent) : Fragment
    {
        public override double Height { get; } = Math.Max(labelTop + (label?.Height ?? 0), top + content.Height);

        public override double? FirstBaseline => label?.FirstBaseline + labelTop ?? content.FirstBaseline + top;

        public override IEnumerable<Fragment> Parts => [content];

        public override void Draw(PageCanvas page, double x, double y)
        {
            label?.Draw(page, x, y + labelTop);
            content.Draw(page, x + indent, y + top);
        }
    }
}
