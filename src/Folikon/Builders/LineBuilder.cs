using Folikon.Layout;
using Folikon.Layout.Blocks;

namespace Folikon;

/// <summary>Changes a horizontal line.</summary>
public sealed class LineBuilder : IBlockSource
{
    private double _thickness = 0.75;
    private double? _before, _after;
    private Color? _color;

    internal LineBuilder() { }

    /// <summary>Sets the colour. Without it, the line has the colour that the theme has for lines.</summary>
    /// <param name="color">The colour.</param>
    public LineBuilder Color(Color color)
    {
        _color = color;
        return this;
    }

    /// <summary>Sets how thick the line is. Without it, it is 0.75 points.</summary>
    /// <param name="thickness">The thickness.</param>
    public LineBuilder Thickness(Length thickness)
    {
        _thickness = thickness.NotNegative(nameof(thickness));
        return this;
    }

    /// <summary>Sets the space above the line.</summary>
    /// <param name="space">How much.</param>
    public LineBuilder SpaceBefore(Length space)
    {
        _before = space.NotNegative(nameof(space));
        return this;
    }

    /// <summary>Sets the space below the line.</summary>
    /// <param name="space">How much.</param>
    public LineBuilder SpaceAfter(Length space)
    {
        _after = space.NotNegative(nameof(space));
        return this;
    }

    Block IBlockSource.Build(BuildContext context)
    {
        var spacing = context.Theme.ParagraphSpacing.Points;
        return new LineBlock(_thickness, (_color ?? context.Theme.Lines).Rgb) { SpaceBefore = _before ?? spacing, SpaceAfter = _after ?? spacing };
    }
}
