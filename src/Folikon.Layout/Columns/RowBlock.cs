using Folikon.Core.Documents;
using Folikon.Layout.Blocks;

namespace Folikon.Layout.Columns;

internal enum VerticalAlignment { Top, Middle, Bottom }

internal static class VerticalAlignmentExtensions
{
    /// <summary>How far something moves down if this much of the height is free.</summary>
    public static double OffsetIn(this VerticalAlignment alignment, double free) => alignment switch
    {
        VerticalAlignment.Middle => free / 2,
        VerticalAlignment.Bottom => free,
        _ => 0,
    };
}

/// <summary>One of several blocks side by side.</summary>
internal sealed record RowItem(ColumnWidth Width, Block Content, VerticalAlignment Alignment = VerticalAlignment.Top);

/// <summary>Blocks side by side. Each one continues on the next page if it needs to. Screen readers read one after the other.</summary>
internal sealed class RowBlock(IReadOnlyList<RowItem> items, double gap) : Block
{
    public override string Description => items.Count == 0 ? "an empty row" : $"a row with {items[0].Content.Description}";

    private double Gaps => gap * Math.Max(0, items.Count - 1);

    public override Placement Place(Space space, LayoutContext context)
    {
        var columns = items.Select(i => i.Width).ToList();
        var widths = ColumnWidths.Solve(columns, [.. items.Select(i => i.Content.MeasureWidth(context))], space.Width - Gaps, Description);

        var parts = new List<PlacedItem>();
        var rests = new List<RowItem>();
        double x = 0, height = 0;
        foreach (var (item, width) in items.Zip(widths))
        {
            var (part, rest) = context.Outline(item.Content.Place(space with { Width = width }, context), width);
            if (part is null) return new(null, this);
            parts.Add(new(part, x, item.Alignment));
            // Items that are done keep their place, so that the others stay in their columns.
            rests.Add(new(new ColumnWidth.Fixed(width), rest ?? new SpacerBlock(0), item.Alignment));
            height = Math.Max(height, part.Height);
            x += width + gap;
        }
        var isDone = rests.All(r => r.Content is SpacerBlock);
        return new(new Row(parts, height), isDone ? null : new RowBlock(rests, gap) { SpaceAfter = SpaceAfter });
    }

    public override WidthNeeds MeasureWidth(LayoutContext context)
    {
        var total = ColumnWidths.Total([.. items.Select(i => i.Width)], [.. items.Select(i => i.Content.MeasureWidth(context))]);
        return new(total.Least + Gaps, total.Comfortable + Gaps, total.Full + Gaps);
    }

    public override void AddStructure(StructureElement parent)
    {
        foreach (var item in items) item.Content.AddStructure(parent.AddChild(StructureType.Group));
    }

    private readonly record struct PlacedItem(Fragment Part, double X, VerticalAlignment Alignment);

    private sealed class Row(List<PlacedItem> items, double height) : Fragment
    {
        public override double Height => height;

        public override double? FirstBaseline => items.Count > 0 ? items[0].Part.FirstBaseline + items[0].Alignment.OffsetIn(height - items[0].Part.Height) : null;

        public override IEnumerable<Fragment> Parts => items.Select(i => i.Part);

        public override void Draw(PageCanvas page, double x, double y)
        {
            foreach (var item in items) item.Part.Draw(page, x + item.X, y + item.Alignment.OffsetIn(height - item.Part.Height));
        }
    }
}
