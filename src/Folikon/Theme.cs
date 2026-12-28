namespace Folikon;

/// <summary>How a document looks. Change what you need and keep the rest.</summary>
/// <example><code>doc.Theme(new Theme { Accent = Color.FromHex("#C00000"), TextSize = 9 });</code></example>
public sealed record Theme
{
    /// <summary>The font for all text.</summary>
    public FontFamily Font { get; init => field = Given.NotNull(value); } = FontFamily.BuiltIn;

    /// <summary>Fonts for characters that <see cref="Font"/> does not contain. The built-in font is always the last one.</summary>
    public IReadOnlyList<FontFamily> Fallbacks { get; init => field = Given.List(value); } = [];

    /// <summary>The size of ordinary text in points. Headings and the space in tables follow it.</summary>
    public double TextSize { get; init => field = value is > 0 and <= 1000 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "The text size must be above 0 and at most 1000 points."); } = 10;

    /// <summary>The distance from one line to the next, as a multiple of the text size.</summary>
    public double LineHeight { get; init => field = value is >= 0.5 and <= 10 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "The line height must be between 0.5 and 10 times the text size."); } = 1.4;

    /// <summary>The space below a paragraph.</summary>
    public Length ParagraphSpacing { get; init => field = value.NotNegative(nameof(value)); } = 8;

    /// <summary>The space between the items of a list, and between paragraphs in the same item.</summary>
    public Length ListItemSpacing { get; init => field = value.NotNegative(nameof(value)); } = 3;

    /// <summary>The colour of ordinary text.</summary>
    public Color Text { get; init; } = Color.FromHex("#101828");

    /// <summary>The colour of headers and footers.</summary>
    public Color Muted { get; init; } = Color.FromHex("#667085");

    /// <summary>The colour of headings of level 1.</summary>
    public Color Accent { get; init; } = Color.FromHex("#1F4E79");

    /// <summary>The colour of links, which are also underlined.</summary>
    public Color Links { get; init; } = Color.FromHex("#1F4E79");

    /// <summary>The colour of thin lines, such as those between table rows.</summary>
    public Color Lines { get; init; } = Color.FromHex("#E4E7EC");

    /// <summary>The colour of the lines below a table's header and above its totals.</summary>
    public Color StrongLines { get; init; } = Color.FromHex("#98A2B3");

    /// <summary>The background of a table's header.</summary>
    public Color TableHeader { get; init; } = Color.FromHex("#F2F4F7");
}
