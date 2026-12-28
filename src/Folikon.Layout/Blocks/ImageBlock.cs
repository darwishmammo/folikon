using System.Globalization;
using Folikon.Core.Documents;
using Folikon.Core.Drawing;
using Folikon.Core.Images;
using Folikon.Layout.Text;

namespace Folikon.Layout.Blocks;

/// <summary>A picture. It always keeps its proportions.</summary>
/// <param name="image">The picture.</param>
/// <param name="description">What it shows, or null if it is only decoration.</param>
/// <param name="name">What to call it in error messages.</param>
/// <param name="width">The width in points. Without a size, the picture is as large as on a screen, but never larger than its place.</param>
/// <param name="height">The height in points. If both are given, the picture is as large as possible within them.</param>
/// <param name="alignment">Where it is if it is narrower than its place.</param>
/// <param name="textStyle">The font and language for text in the picture. Without it, it is the built-in font.</param>
internal sealed class ImageBlock(IPicture image, string? description, string name, double? width, double? height, HorizontalAlignment alignment, TextStyle? textStyle = null) : Block
{
    private const double PointsPerPixel = 0.75; // 96 pixels per inch

    private StructureElement? _figure;
    private PictureFonts? _fonts;

    public override string Description => $"the image '{name}'";

    private bool HasSize => width is not null || height is not null;

    public override Placement Place(Space space, LayoutContext context)
    {
        if (_fonts is null && textStyle is not null && image is VectorPicture picture)
        {
            _fonts = new(context, textStyle);
            _fonts.Check(picture, name);
        }
        var (w, h) = Size();
        if (!HasSize)
        {
            (w, h) = Shrink(w, h, space.Width / w);
            if (space.IsFresh && space.Height > 0) (w, h) = Shrink(w, h, space.Height / h);
        }
        var fitsNever = w > space.Width + Space.Tolerance || space.IsFresh && !space.HasRoomFor(h);
        if (fitsNever)
        {
            throw new DocumentException(string.Create(CultureInfo.InvariantCulture,
                $"There is no room for {Description}. It is {w:0.#} × {h:0.#} points, but its place has only {space.Width:0.#} × {space.Height:0.#} points. Give it a smaller size, or none to make it fit."));
        }
        return space.HasRoomFor(h) ? new(new Picture(this, alignment.OffsetIn(space.Width - w), w, h), null) : new(null, this);
    }

    /// <summary>A picture without a size can always be smaller, so it does not take room that words next to it need.</summary>
    public override WidthNeeds MeasureWidth(LayoutContext context)
    {
        const double recognisable = 36;
        var full = Size().Width;
        return HasSize ? new(full, full, full) : new(1, Math.Min(recognisable, full), full);
    }

    public override void AddStructure(StructureElement parent)
    {
        if (description is null) return;
        _figure = parent.AddChild(StructureType.Figure);
        _figure.Description = description;
    }

    private (double Width, double Height) Size()
    {
        double w = image.Width * PointsPerPixel, h = image.Height * PointsPerPixel;
        if (!HasSize) return (w, h);
        var scale = Math.Min(width / w ?? double.MaxValue, height / h ?? double.MaxValue);
        return (w * scale, h * scale);
    }

    private static (double, double) Shrink(double w, double h, double scale) => scale < 1 ? (w * scale, h * scale) : (w, h);

    private void Draw(PageCanvas page, double x, double y, double w, double h) => page.DrawImage(_figure, image, x, y, w, h, _fonts);

    private sealed class Picture(ImageBlock block, double left, double width, double height) : Fragment
    {
        public override double Height => height;

        public override void Draw(PageCanvas page, double x, double y) => block.Draw(page, x + left, y, width, height);
    }
}
