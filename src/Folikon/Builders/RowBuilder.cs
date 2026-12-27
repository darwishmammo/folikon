using Folikon.Layout;
using Folikon.Layout.Columns;

namespace Folikon;

/// <summary>Adds columns side by side, from left to right. Screen readers read one after the other.</summary>
public sealed class RowBuilder : IBlockSource
{
    private readonly DocumentSettings _settings;
    private readonly List<RowItemBuilder> _items = [];
    private double _gap = 12;

    internal RowBuilder(DocumentSettings settings) => _settings = settings;

    /// <summary>Adds a column that shares the width equally with others of this kind.</summary>
    /// <param name="content">Adds the content.</param>
    public RowItemBuilder Item(Action<ContainerBuilder> content) => Share(1, content);

    /// <summary>Adds a column with a fixed width.</summary>
    /// <param name="width">The width.</param>
    /// <param name="content">Adds the content.</param>
    public RowItemBuilder Item(Length width, Action<ContainerBuilder> content) => Add(new ColumnWidth.Fixed(width.NotNegative(nameof(width))), content);

    /// <summary>Adds a column that shares the width with others.</summary>
    /// <param name="weight">Its share: a column with 2 is twice as wide as one with 1.</param>
    /// <param name="content">Adds the content.</param>
    public RowItemBuilder Share(double weight, Action<ContainerBuilder> content) => Add(ColumnSize.Share(weight).Width, content);

    /// <summary>Adds a column that is as wide as its content.</summary>
    /// <param name="content">Adds the content.</param>
    public RowItemBuilder Fit(Action<ContainerBuilder> content) => Add(new ColumnWidth.Content(Grows: false), content);

    /// <summary>Sets the distance between columns. Without it, it is 12 points.</summary>
    /// <param name="gap">The distance.</param>
    public RowBuilder Gap(Length gap)
    {
        _gap = gap.NotNegative(nameof(gap));
        return this;
    }

    Block IBlockSource.Build(BuildContext context) => new RowBlock([.. _items.Select(i => i.Build(context))], _gap) { SpaceAfter = context.Theme.ParagraphSpacing.Points };

    private RowItemBuilder Add(ColumnWidth width, Action<ContainerBuilder> content)
    {
        var item = new RowItemBuilder(width, new ContainerBuilder(_settings, null).Nested("a row", content));
        _items.Add(item);
        return item;
    }
}

/// <summary>Changes one column of a row.</summary>
public sealed class RowItemBuilder
{
    private readonly ColumnWidth _width;
    private readonly ContainerBuilder _content;
    private VerticalAlignment _alignment;

    internal RowItemBuilder(ColumnWidth width, ContainerBuilder content) => (_width, _content) = (width, content);

    /// <summary>Centres the content vertically if another column is higher.</summary>
    public RowItemBuilder AlignMiddle()
    {
        _alignment = VerticalAlignment.Middle;
        return this;
    }

    /// <summary>Puts the content at the bottom if another column is higher.</summary>
    public RowItemBuilder AlignBottom()
    {
        _alignment = VerticalAlignment.Bottom;
        return this;
    }

    internal RowItem Build(BuildContext context) => new(_width, _content.Build(context), _alignment);
}
