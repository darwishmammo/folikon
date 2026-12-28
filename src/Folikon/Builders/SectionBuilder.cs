using Folikon.Layout;
using Folikon.Layout.Blocks;

namespace Folikon;

/// <summary>
/// Adds the content of a section, and changes its pages. What is not set is as in the rest of the document. Page numbers
/// continue.
/// </summary>
public sealed class SectionBuilder : ContainerBuilder
{
    internal SectionBuilder(DocumentSettings settings) : base(settings, place: null) { }

    internal PageSize? PageSize { get; private set; }
    internal Edges? PageMargins { get; private set; }
    internal ContainerBuilder? PageHeader { get; private set; }
    internal ContainerBuilder? PageFooter { get; private set; }
    internal (bool IsSet, ImageSource? Image) PageBackground { get; private set; }

    /// <summary>Sets a picture behind everything on the pages of the section.</summary>
    /// <param name="image">The picture, or null for none.</param>
    public SectionBuilder Background(ImageSource? image)
    {
        PageBackground = (true, image);
        return this;
    }

    /// <summary>Sets the size of the pages.</summary>
    /// <param name="size">The size, such as <c>PageSize.A4.Landscape()</c>.</param>
    public SectionBuilder Page(PageSize size)
    {
        ArgumentNullException.ThrowIfNull(size);
        PageSize = size;
        return this;
    }

    /// <summary>Sets the same margin on all sides.</summary>
    /// <param name="all">The margin.</param>
    public SectionBuilder Margins(Length all) => Margins(all, all, all, all);

    /// <summary>Sets the margins.</summary>
    /// <param name="top">Above the header or content.</param>
    /// <param name="right">On the right.</param>
    /// <param name="bottom">Below the footer or content.</param>
    /// <param name="left">On the left.</param>
    public SectionBuilder Margins(Length top, Length right, Length bottom, Length left)
    {
        PageMargins = new(top.NotNegative(nameof(top)), right.NotNegative(nameof(right)), bottom.NotNegative(nameof(bottom)), left.NotNegative(nameof(left)));
        return this;
    }

    /// <summary>Sets what is at the top of every page of the section. Without content, there is no header.</summary>
    /// <param name="content">Adds the content.</param>
    public SectionBuilder Header(Action<ContainerBuilder> content)
    {
        PageHeader = Nested("the header", content);
        return this;
    }

    /// <summary>Sets what is at the bottom of every page of the section. Without content, there is no footer.</summary>
    /// <param name="content">Adds the content.</param>
    public SectionBuilder Footer(Action<ContainerBuilder> content)
    {
        PageFooter = Nested("the footer", content);
        return this;
    }
}

/// <summary>Where a section is between the other blocks of the document.</summary>
internal sealed class SectionPlace(SectionBuilder section) : IBlockSource
{
    public SectionBuilder Section => section;

    Block IBlockSource.Build(BuildContext context) => throw new InvalidOperationException("A section is not a block. It is built by the document.");
}
