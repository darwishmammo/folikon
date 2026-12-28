using Folikon.Layout;
using Folikon.Layout.Blocks;
using Folikon.Layout.Text;

namespace Folikon;

/// <summary>
/// Changes an image. It always keeps its proportions. Without a size it is as large as on a screen, but never
/// larger than its place.
/// </summary>
public sealed class ImageBuilder : IBlockSource
{
    private readonly ImageSource _image;
    private readonly string? _description;
    private double? _width, _height;
    private HorizontalAlignment _alignment;

    internal ImageBuilder(ImageSource image, string? description) => (_image, _description) = (image, description);

    /// <summary>Sets the width. With a height as well, the image is as large as possible within both.</summary>
    /// <param name="width">The width.</param>
    public ImageBuilder Width(Length width)
    {
        _width = Positive(width, nameof(width));
        return this;
    }

    /// <summary>Sets the height. With a width as well, the image is as large as possible within both.</summary>
    /// <param name="height">The height.</param>
    public ImageBuilder Height(Length height)
    {
        _height = Positive(height, nameof(height));
        return this;
    }

    /// <summary>Centres an image that is narrower than its place.</summary>
    public ImageBuilder AlignCenter()
    {
        _alignment = HorizontalAlignment.Center;
        return this;
    }

    /// <summary>Puts an image that is narrower than its place on the right.</summary>
    public ImageBuilder AlignRight()
    {
        _alignment = HorizontalAlignment.Right;
        return this;
    }

    Block IBlockSource.Build(BuildContext context)
    {
        foreach (var warning in _image.Warnings) context.Report(warning);
        return new ImageBlock(_image.Image, _description, _image.Name, _width, _height, _alignment, context.Style) { SpaceAfter = context.Theme.ParagraphSpacing.Points };
    }

    private static double Positive(Length length, string name) => length.NotNegative(name) > 0
        ? length.Points
        : throw new ArgumentOutOfRangeException(name, length.Points, "An image cannot have a size of 0.");
}
