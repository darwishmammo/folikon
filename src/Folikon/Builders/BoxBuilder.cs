using Folikon.Layout;
using Folikon.Layout.Blocks;
using Folikon.Layout.Text;

namespace Folikon;

/// <summary>Changes a box. If it continues on another page, it is complete on each one.</summary>
public sealed class BoxBuilder : IBlockSource
{
    private readonly ContainerBuilder _content;
    private BoxStyle _style = new();
    private double? _borderWidth;
    private Color? _borderColor;

    internal BoxBuilder(ContainerBuilder content) => _content = content;

    /// <summary>Sets the space between border and content on all sides.</summary>
    /// <param name="all">How much.</param>
    public BoxBuilder Padding(Length all) => Padding(all, all);

    /// <summary>Sets the space between border and content.</summary>
    /// <param name="vertical">Above and below.</param>
    /// <param name="horizontal">On the left and right.</param>
    public BoxBuilder Padding(Length vertical, Length horizontal)
    {
        double v = vertical.NotNegative(nameof(vertical)), h = horizontal.NotNegative(nameof(horizontal));
        return Change(s => s with { Padding = new(v, h, v, h) });
    }

    /// <summary>Fills the box with a colour.</summary>
    /// <param name="color">The colour.</param>
    public BoxBuilder Background(Color color) => Change(s => s with { Background = color.Rgb });

    /// <summary>Draws a thin border in the colour of the theme's strong lines.</summary>
    public BoxBuilder Border()
    {
        _borderWidth = 0.75;
        return this;
    }

    /// <summary>Draws a border.</summary>
    /// <param name="thickness">How thick it is.</param>
    /// <param name="color">Its colour.</param>
    public BoxBuilder Border(Length thickness, Color color)
    {
        (_borderWidth, _borderColor) = (thickness.NotNegative(nameof(thickness)), color);
        return this;
    }

    /// <summary>Makes the box narrower than its place.</summary>
    /// <param name="width">The width including padding and border.</param>
    public BoxBuilder Width(Length width)
    {
        var points = width.NotNegative(nameof(width));
        return Change(s => s with { Width = points });
    }

    /// <summary>Centres a box that is narrower than its place.</summary>
    public BoxBuilder AlignCenter() => Change(s => s with { Alignment = HorizontalAlignment.Center });

    /// <summary>Puts a box that is narrower than its place on the right.</summary>
    public BoxBuilder AlignRight() => Change(s => s with { Alignment = HorizontalAlignment.Right });

    Block IBlockSource.Build(BuildContext context) => new BoxBlock(_content.Build(context),
        _style with { BorderWidth = _borderWidth ?? 0, BorderColor = (_borderColor ?? context.Theme.StrongLines).Rgb }) { SpaceAfter = context.Theme.ParagraphSpacing.Points };

    private BoxBuilder Change(Func<BoxStyle, BoxStyle> change)
    {
        _style = change(_style);
        return this;
    }
}
