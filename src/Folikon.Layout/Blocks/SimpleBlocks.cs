using System.Globalization;
using Folikon.Core.Documents;

namespace Folikon.Layout.Blocks;

/// <summary>Continues on a new page. Only has an effect directly in a <see cref="StackBlock"/>.</summary>
internal sealed class PageBreakBlock : Block
{
    public override string Description => "a page break";

    public override Placement Place(Space space, LayoutContext context) => new(new EmptyFragment(0), null);

    public override WidthNeeds MeasureWidth(LayoutContext context) => default;
}

/// <summary>Extra space. What does not fit at the end of a page is left out.</summary>
internal sealed class SpacerBlock(double height) : Block
{
    public override string Description => "a space";

    public override Placement Place(Space space, LayoutContext context) => new(new EmptyFragment(Math.Min(height, space.Height)), null);

    public override WidthNeeds MeasureWidth(LayoutContext context) => default;
}

internal sealed class EmptyFragment(double height) : Fragment
{
    public override double Height => height;

    public override void Draw(PageCanvas page, double x, double y) { }
}

/// <summary>A horizontal line over the full width.</summary>
internal sealed class LineBlock(double thickness, RgbColor color) : Block
{
    public override string Description => "a line";

    public override Placement Place(Space space, LayoutContext context) =>
        space.HasRoomFor(thickness) ? new(new Line(space.Width, thickness, color), null)
        : !space.IsFresh ? new(null, this)
        : throw new DocumentException(string.Create(CultureInfo.InvariantCulture, $"There is no room for a line. It is {thickness:0.#} points thick, but its place is only {space.Height:0.#} points high. Make it thinner."));

    public override WidthNeeds MeasureWidth(LayoutContext context) => default;

    private sealed class Line(double width, double thickness, RgbColor color) : Fragment
    {
        public override double Height => thickness;

        public override void Draw(PageCanvas page, double x, double y) => page.FillDecoration(x, y, width, thickness, color);
    }
}

/// <summary>Content that moves to the next page as a whole. Only content taller than a page is divided.</summary>
internal sealed class KeepTogetherBlock : Block
{
    private readonly Block _content;

    public KeepTogetherBlock(Block content)
    {
        _content = content;
        SpaceBefore = content.SpaceBefore;
        SpaceAfter = content.SpaceAfter;
    }

    public override bool StaysWithNext => _content.StaysWithNext;
    public override string Description => _content.Description;

    public override Placement Place(Space space, LayoutContext context)
    {
        var placement = _content.Place(space, context);
        return space.IsFresh || placement is { Part: not null, Rest: null } ? placement : new(null, this);
    }

    public override WidthNeeds MeasureWidth(LayoutContext context) => _content.MeasureWidth(context);

    public override void AddStructure(StructureElement parent) => _content.AddStructure(parent);
}
