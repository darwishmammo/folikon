using System.Globalization;
using Folikon.Core.Documents;
using Folikon.Layout.Text;

namespace Folikon.Layout.Blocks;

/// <summary>Distances on the four sides, in points.</summary>
internal readonly record struct Edges(double Top, double Right, double Bottom, double Left)
{
    public Edges(double all) : this(all, all, all, all) { }

    public double Horizontal => Left + Right;
    public double Vertical => Top + Bottom;
}

/// <summary>What surrounds the content of a box. Without a width, the box is as wide as its place.</summary>
internal sealed record BoxStyle
{
    public Edges Padding { get; init; }
    public RgbColor? Background { get; init; }
    public double BorderWidth { get; init; }
    public RgbColor BorderColor { get; init; }
    public double? Width { get; init; }
    public HorizontalAlignment Alignment { get; init; }
}

/// <summary>Content with padding, a background and a border. On each page, the box is complete.</summary>
internal sealed class BoxBlock(Block content, BoxStyle style) : Block
{
    private double ExtraWidth => style.Padding.Horizontal + 2 * style.BorderWidth;
    private double ExtraHeight => style.Padding.Vertical + 2 * style.BorderWidth;

    public override string Description => $"a box with {content.Description}";

    public override Placement Place(Space space, LayoutContext context)
    {
        var width = style.Width ?? space.Width;
        if (width > space.Width + Space.Tolerance || width < ExtraWidth)
        {
            throw new DocumentException(string.Create(CultureInfo.InvariantCulture,
                $"There is no room for {Description}. It is {Math.Max(width, ExtraWidth):0.#} points wide with its padding and border, but its place has only {space.Width:0.#} points. Make the box narrower or its place wider."));
        }
        var (part, rest) = content.Place(new(width - ExtraWidth, Math.Max(0, space.Height - ExtraHeight), space.IsFresh), context);
        if (part is null) return new(null, this);
        // Content without any height fits everywhere, but the padding and border around it do not.
        if (!space.HasRoomFor(part.Height + ExtraHeight))
        {
            if (!space.IsFresh) return new(null, this);
            throw new DocumentException(string.Create(CultureInfo.InvariantCulture,
                $"There is no room for {Description}. Its padding and border alone are {ExtraHeight:0.#} points high, but its place has only {space.Height:0.#} points. Use less padding, or make more room on the page."));
        }
        return new(new Box(part, style, style.Alignment.OffsetIn(space.Width - width), width, part.Height + ExtraHeight), rest is null ? null : new BoxBlock(rest, style) { SpaceAfter = SpaceAfter });
    }

    public override WidthNeeds MeasureWidth(LayoutContext context)
    {
        if (style.Width is { } width) return new(width, width, width);
        var needs = content.MeasureWidth(context);
        return new(needs.Least + ExtraWidth, needs.Comfortable + ExtraWidth, needs.Full + ExtraWidth);
    }

    public override void AddStructure(StructureElement parent) => content.AddStructure(parent);

    private sealed class Box(Fragment content, BoxStyle style, double left, double width, double height) : Fragment
    {
        public override double Height => height;

        public override double? FirstBaseline => content.FirstBaseline + style.BorderWidth + style.Padding.Top;

        public override IEnumerable<Fragment> Parts => [content];

        public override void Draw(PageCanvas page, double x, double y)
        {
            x += left;
            if (style.Background is { } background) page.FillDecoration(x, y, width, height, background);
            if (style.BorderWidth is > 0 and var border)
            {
                page.FillDecoration(x, y, width, border, style.BorderColor);
                page.FillDecoration(x, y + height - border, width, border, style.BorderColor);
                page.FillDecoration(x, y + border, border, height - 2 * border, style.BorderColor);
                page.FillDecoration(x + width - border, y + border, border, height - 2 * border, style.BorderColor);
            }
            content.Draw(page, x + style.BorderWidth + style.Padding.Left, y + style.BorderWidth + style.Padding.Top);
        }
    }
}
