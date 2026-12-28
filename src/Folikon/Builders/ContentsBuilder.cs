using Folikon.Layout;
using Folikon.Layout.Blocks;

namespace Folikon;

/// <summary>Changes how a table of contents looks.</summary>
public sealed class ContentsBuilder : IBlockSource
{
    private readonly int _levels;
    private readonly bool _hasTitle;
    private bool _hasDots = true;
    private bool? _isFirstLevelBold;

    /// <param name="levels">How many levels are listed.</param>
    /// <param name="hasTitle">True if a heading is directly above.</param>
    internal ContentsBuilder(int levels, bool hasTitle) => (_levels, _hasTitle) = (levels, hasTitle);

    /// <summary>Sets whether dots lead from the titles to the page numbers. Without this, they do.</summary>
    /// <param name="show">False for no dots.</param>
    public ContentsBuilder Dots(bool show)
    {
        _hasDots = show;
        return this;
    }

    /// <summary>Sets whether titles of the outermost level are bold. Without this, they are if there are others below them.</summary>
    /// <param name="bold">True for bold.</param>
    public ContentsBuilder FirstLevelBold(bool bold)
    {
        _isFirstLevelBold = bold;
        return this;
    }

    Block IBlockSource.Build(BuildContext context)
    {
        if (context.Anchors is not { } anchors)
            throw new DocumentException("There cannot be a table of contents in a header or footer, because screen readers skip them. Put it into the document.");
        var (style, theme) = (context.Style, context.Theme);
        return new ContentsBlock(anchors.Headings, anchors.AddContents(), _hasTitle, new()
        {
            Levels = _levels,
            Text = style,
            Dots = _hasDots ? style with { Color = theme.Muted.Rgb } : null,
            IsFirstLevelBold = _isFirstLevelBold,
            Spacing = theme.ListItemSpacing.Points,
            GroupSpacing = theme.ParagraphSpacing.Points,
        }) { SpaceAfter = theme.ParagraphSpacing.Points };
    }
}
