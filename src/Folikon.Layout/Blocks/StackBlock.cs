using Folikon.Core.Documents;

namespace Folikon.Layout.Blocks;

/// <summary>Blocks below each other, on as many pages as they need.</summary>
internal sealed class StackBlock : Block
{
    private readonly IReadOnlyList<Block> _children;
    private readonly int _next;
    private readonly Block? _started;

    public StackBlock(IReadOnlyList<Block> children) : this(children, 0, null) { }

    /// <param name="children">All blocks, also those that are already placed.</param>
    /// <param name="next">The first one that is not placed at all.</param>
    /// <param name="started">The rest of the one before it, if it continues on this page.</param>
    private StackBlock(IReadOnlyList<Block> children, int next, Block? started)
    {
        (_children, _next, _started) = (children, next, started);
        if (Count == 0) return;
        SpaceBefore = this[0].SpaceBefore;
        SpaceAfter = this[Count - 1].SpaceAfter;
    }

    public override bool StaysWithNext => Count > 0 && this[Count - 1].StaysWithNext;

    public override string Description => Count == 0 ? "an empty group of blocks" : this[0].Description;

    private int Count => _children.Count - _next + (_started is null ? 0 : 1);

    private Block this[int index] => _started is null ? _children[_next + index] : index == 0 ? _started : _children[_next + index - 1];

    public override Placement Place(Space space, LayoutContext context)
    {
        var placed = new List<(Fragment Part, double Y)>();
        double y = 0, spaceAfter = 0;
        // Headings and the like that must stay with the block after them: the first one, and how much stood before it.
        (int Child, int Placed, double Y)? chain = null;

        for (var i = 0; i < Count; i++)
        {
            var child = this[i];
            if (child is PageBreakBlock)
            {
                if (placed.Count == 0 && space.IsAtTop) continue;
                while (i < Count && this[i] is PageBreakBlock) i++;
                return new(new Stack(placed, y), i < Count ? RestFrom(i) : null);
            }

            var gap = placed.Count == 0 ? 0 : Math.Max(spaceAfter, child.SpaceBefore);
            var room = new Space(space.Width, Math.Max(0, space.Height - y - gap), space.IsFresh && placed.Count == 0) { IsAtTop = space.IsAtTop && placed.Count == 0 };
            var (part, rest) = context.Outline(child.Place(room, context), space.Width);
            // A heading is not divided if it can stand on the next page as a whole.
            if (part is not null && rest is not null && child.StaysWithNext && !room.IsFresh) part = null;
            if (part is null)
            {
                if (chain is { } start && !(space.IsFresh && start.Placed == 0))
                {
                    placed.RemoveRange(start.Placed, placed.Count - start.Placed);
                    return new(placed.Count == 0 ? null : new Stack(placed, start.Y), RestFrom(start.Child));
                }
                return new(placed.Count == 0 ? null : new Stack(placed, y), RestFrom(i));
            }

            // Empty paragraphs and the like leave no trace, not even the space around them.
            if (part.Height == 0 && rest is null) continue;
            if (!child.StaysWithNext) chain = child is SpacerBlock or LineBlock ? chain : null;
            else chain ??= (i, placed.Count, y);
            placed.Add((part, y + gap));
            y += gap + part.Height;
            spaceAfter = child.SpaceAfter;
            if (rest is not null) return new(new Stack(placed, y), new StackBlock(_children, IndexAfter(i), rest));
        }
        return new(new Stack(placed, y), null);
    }

    public override WidthNeeds MeasureWidth(LayoutContext context)
    {
        var needs = default(WidthNeeds);
        for (var i = 0; i < Count; i++)
        {
            var child = this[i].MeasureWidth(context);
            needs = new(Math.Max(needs.Least, child.Least), Math.Max(needs.Comfortable, child.Comfortable), Math.Max(needs.Full, child.Full));
        }
        return needs;
    }

    public override void AddStructure(StructureElement parent)
    {
        for (var i = 0; i < Count; i++) this[i].AddStructure(parent);
    }

    private StackBlock RestFrom(int index) => _started is not null && index == 0 ? this : new(_children, IndexAfter(index) - 1, null);

    /// <summary>Where the block after the given one is in the list of all blocks.</summary>
    private int IndexAfter(int index) => _next + index + (_started is null ? 1 : 0);

    private sealed class Stack(List<(Fragment Part, double Y)> parts, double height) : Fragment
    {
        public override double Height => height;

        public override double? FirstBaseline => parts.Count > 0 ? parts[0].Y + parts[0].Part.FirstBaseline : null;

        public override IEnumerable<Fragment> Parts => parts.Select(p => p.Part);

        public override void Draw(PageCanvas page, double x, double y)
        {
            foreach (var (part, top) in parts) part.Draw(page, x, y + top);
        }
    }
}
