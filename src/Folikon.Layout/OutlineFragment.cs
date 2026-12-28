using Folikon.Core.Documents;

namespace Folikon.Layout;

/// <summary>Draws a thin line around another fragment, so that developers can see where blocks begin and end.</summary>
internal sealed class OutlineFragment(Fragment content, double width) : Fragment
{
    private const double Thickness = 0.25;
    private static readonly RgbColor Color = new(230, 0, 120);

    public override double Height => content.Height;

    public override double? FirstBaseline => content.FirstBaseline;

    public override IEnumerable<Fragment> Parts => [content];

    public override void Draw(PageCanvas page, double x, double y)
    {
        content.Draw(page, x, y);
        page.FillDecoration(x, y, width, Thickness, Color);
        page.FillDecoration(x, y + Height - Thickness, width, Thickness, Color);
        page.FillDecoration(x, y, Thickness, Height, Color);
        page.FillDecoration(x + width - Thickness, y, Thickness, Height, Color);
    }
}
