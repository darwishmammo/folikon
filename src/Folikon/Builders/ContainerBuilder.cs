using Folikon.Layout;
using Folikon.Layout.Blocks;

namespace Folikon;

/// <summary>
/// Collects content from top to bottom. The document itself, headers, boxes, columns and table cells
/// are all containers, so a method that takes a container can be used in any of them.
/// </summary>
public class ContainerBuilder
{
    private readonly List<IBlockSource> _content = [];
    private readonly string? _place;

    /// <param name="settings">The settings of the document.</param>
    /// <param name="place">Where the container is, such as "a box", or null for the document itself.</param>
    internal ContainerBuilder(DocumentSettings settings, string? place) => (Settings, _place) = (settings, place);

    /// <summary>Writes numbers, money and dates in the document's culture, which must be set before.</summary>
    /// <exception cref="DocumentException">The document has no culture yet.</exception>
    public Formats Format => new(Settings.NeedCulture());

    internal DocumentSettings Settings { get; }

    /// <summary>What was added so far.</summary>
    internal IReadOnlyList<IBlockSource> Content => _content;

    internal bool IsEmpty => _content.TrueForAll(c => c is SectionPlace { Section.IsEmpty: true });

    /// <summary>Adds a heading. Screen readers use headings to find their way, so levels must not be skipped.</summary>
    /// <param name="text">The text.</param>
    /// <param name="level">1 for the title of the document, up to 6.</param>
    public ParagraphBuilder Heading(string text, int level = 1)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (level is < 1 or > 6) throw new DocumentException($"A heading cannot have level {level}. Use a level from 1 to 6.");
        return Add(new ParagraphBuilder(new TextBuilder().Text(text), level));
    }

    /// <summary>Adds a paragraph. If the text is null or empty, it takes no space.</summary>
    /// <param name="text">The text. Line breaks in it start a new line.</param>
    public ParagraphBuilder Paragraph(string? text) => Add(new ParagraphBuilder(new TextBuilder().Text(text), headingLevel: 0));

    /// <summary>Adds a paragraph in several styles.</summary>
    /// <param name="text">Adds the parts of the text.</param>
    /// <example><code>doc.Paragraph(p => p.Text("Please pay by ").Text("31 January").Bold());</code></example>
    public ParagraphBuilder Paragraph(Action<TextBuilder> text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var builder = new TextBuilder();
        text(builder);
        return Add(new ParagraphBuilder(builder, headingLevel: 0));
    }

    /// <summary>Adds the page number and the number of pages.</summary>
    /// <param name="format">The text, in which {0} is the page number and {1} the number of pages, such as "Page {0} of {1}".</param>
    public ParagraphBuilder PageNumbers(string format) => Add(new ParagraphBuilder(TextBuilder.ForPageNumbers(format), headingLevel: 0));

    /// <summary>Adds a list with bullets.</summary>
    /// <param name="items">Adds the items.</param>
    /// <example><code>doc.List(l => { l.Item("First"); l.Item("Second"); });</code></example>
    public ListBuilder List(Action<ListBuilder> items) => AddList(items, isNumbered: false);

    /// <summary>Adds a list with numbers.</summary>
    /// <param name="items">Adds the items.</param>
    public ListBuilder NumberedList(Action<ListBuilder> items) => AddList(items, isNumbered: true);

    /// <summary>
    /// Adds a table of contents with all headings that follow, their pages, and links to them. Headings before it, such as
    /// "Contents", are not listed. At the end of a document, where no heading follows, it lists all headings before it
    /// instead, except for one directly above it, which is its title.
    /// </summary>
    /// <param name="levels">How many levels of headings are listed, from 1 to 6.</param>
    public ContentsBuilder TableOfContents(int levels = 3)
    {
        if (levels is < 1 or > 6) throw new DocumentException($"A table of contents cannot have {levels} levels. Use 1 to 6.");
        return Add(new ContentsBuilder(levels, hasTitle: _content is [.., ParagraphBuilder { IsHeading: true }]));
    }

    /// <summary>Adds columns side by side.</summary>
    /// <param name="columns">Adds the columns from left to right.</param>
    public RowBuilder Row(Action<RowBuilder> columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        var row = new RowBuilder(Settings);
        columns(row);
        return Add(row);
    }

    /// <summary>Adds a box, which can have a background, a border and padding.</summary>
    /// <param name="content">Adds the content of the box.</param>
    public BoxBuilder Box(Action<ContainerBuilder> content) => Add(new BoxBuilder(Nested("a box", content)));

    /// <summary>Adds an image from a file.</summary>
    /// <param name="path">The PNG, JPEG or SVG file.</param>
    /// <param name="alt">What the image shows, for people who cannot see it.</param>
    public ImageBuilder Image(string path, string alt) => Image(ImageSource.FromFile(path), alt);

    /// <summary>Adds an image.</summary>
    /// <param name="image">The image.</param>
    /// <param name="alt">What the image shows, for people who cannot see it.</param>
    public ImageBuilder Image(ImageSource image, string alt)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (string.IsNullOrWhiteSpace(alt))
            throw new DocumentException($"The image '{image.Name}' has no description, so people who cannot see it would miss it. Say in alt what it shows, or use DecorativeImage if it adds nothing to the content.");
        return Add(new ImageBuilder(image, alt));
    }

    /// <summary>Adds an image that adds nothing to the content. Screen readers skip it.</summary>
    /// <param name="image">The image.</param>
    public ImageBuilder DecorativeImage(ImageSource image)
    {
        ArgumentNullException.ThrowIfNull(image);
        return Add(new ImageBuilder(image, null));
    }

    /// <summary>Adds a table with one row for each item. Its header is repeated on every page.</summary>
    /// <param name="rows">The items. The list is read once, right away. The values of the columns are read later, each time the document is saved.</param>
    /// <param name="columns">Adds the columns, and totals if there are any.</param>
    /// <typeparam name="T">The type of the items.</typeparam>
    public TableBuilder<T> Table<T>(IEnumerable<T> rows, Action<TableBuilder<T>> columns)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(columns);
        var table = new TableBuilder<T>([.. rows]);
        columns(table);
        return Add(table);
    }

    /// <summary>Adds a table whose cells are written one by one. They can span columns and rows and contain anything.</summary>
    /// <param name="table">Adds columns and rows.</param>
    public FreeTableBuilder Table(Action<FreeTableBuilder> table)
    {
        ArgumentNullException.ThrowIfNull(table);
        var builder = new FreeTableBuilder(Settings);
        table(builder);
        return Add(builder);
    }

    /// <summary>Adds a thin horizontal line.</summary>
    public LineBuilder Line() => Add(new LineBuilder());

    /// <summary>Adds extra space. At the end of a page, it does not continue on the next one.</summary>
    /// <param name="height">How much.</param>
    public void Space(Length height)
    {
        var points = height.NotNegative(nameof(height));
        Add(new Simple(_ => new SpacerBlock(points)));
    }

    /// <summary>Continues on a new page. Only possible between the blocks of the document itself.</summary>
    /// <exception cref="DocumentException">The container is part of something else, such as a box.</exception>
    public void PageBreak()
    {
        if (_place is not null) throw new DocumentException($"There cannot be a page break inside {_place}. Put it between the blocks of the document.");
        Add(new Simple(_ => new PageBreakBlock()));
    }

    /// <summary>Adds content that moves to the next page together if it does not fit on this one.</summary>
    /// <param name="content">Adds the content.</param>
    public void KeepTogether(Action<ContainerBuilder> content)
    {
        var group = Nested("content that is kept together", content);
        Add(new Simple(c => new KeepTogetherBlock(group.Build(c))));
    }

    internal StackBlock Build(BuildContext context) => new([.. _content.Select(c => c.Build(context))]);

    internal ContainerBuilder Nested(string place, Action<ContainerBuilder> content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var builder = new ContainerBuilder(Settings, place);
        Settings.Fill(builder, content);
        return builder;
    }

    private ListBuilder AddList(Action<ListBuilder> items, bool isNumbered)
    {
        ArgumentNullException.ThrowIfNull(items);
        var list = new ListBuilder(Settings, isNumbered);
        items(list);
        return Add(list);
    }

    private protected T Add<T>(T content) where T : IBlockSource
    {
        _content.Add(content);
        return content;
    }

    private sealed class Simple(Func<BuildContext, Block> build) : IBlockSource
    {
        public Block Build(BuildContext context) => build(context);
    }
}
