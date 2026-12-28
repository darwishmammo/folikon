using Folikon.Layout;
using Folikon.Layout.Text;

namespace Folikon;

/// <summary>Adds the parts of a paragraph. Methods such as <see cref="Bold"/> change the part added last.</summary>
public sealed class TextBuilder
{
    private enum Kind { Text, PageNumber, PageCount }

    private readonly record struct Part(Kind Kind, string? Text, TextChanges Changes);

    private readonly List<Part> _parts = [];

    internal TextBuilder() { }

    /// <summary>Adds text. If it is null, nothing is added.</summary>
    /// <param name="text">The text. Line breaks in it start a new line.</param>
    public TextBuilder Text(string? text) => Add(Kind.Text, text);

    /// <summary>Starts a new line within the paragraph.</summary>
    public TextBuilder LineBreak() => Text("\n");

    /// <summary>Makes the last part bold.</summary>
    public TextBuilder Bold() => Change(c => c.Bold = true);

    /// <summary>Makes the last part italic.</summary>
    public TextBuilder Italic() => Change(c => c.Italic = true);

    /// <summary>Sets the size of the last part.</summary>
    /// <param name="points">The size in points.</param>
    public TextBuilder Size(double points) => Change(c => c.Size = points);

    /// <summary>Sets the colour of the last part.</summary>
    /// <param name="color">The colour.</param>
    public TextBuilder Color(Color color) => Change(c => c.Color = color);

    /// <summary>Says that the last part is in another language, so that screen readers use the right voice.</summary>
    /// <param name="code">A language code such as "fr" or "fr-FR".</param>
    public TextBuilder Language(string code) => Change(c => c.SetLanguage(code));

    /// <summary>Makes the last part a link to a website, an e-mail address or a telephone number.</summary>
    /// <param name="address">An address that starts with "https:", "http:", "mailto:" or "tel:".</param>
    /// <param name="description">What readers show and say about the link, if its text alone does not say enough, such as "more".</param>
    public TextBuilder Link(string address, string? description = null) => Change(c => c.SetLink(address, description));

    /// <summary>Makes the last part a link to another place in the document.</summary>
    /// <param name="anchor">The name that <see cref="ParagraphBuilder.Anchor"/> gives to the place.</param>
    public TextBuilder LinkTo(string anchor) => Change(c => c.SetLinkTo(anchor));

    /// <summary>Turns "Page {0} of {1}" into text, page number and number of pages.</summary>
    internal static TextBuilder ForPageNumbers(string format)
    {
        ArgumentNullException.ThrowIfNull(format);
        var builder = new TextBuilder();
        for (var start = 0; start < format.Length;)
        {
            var open = format.IndexOf('{', start);
            if (open < 0) return builder.Text(format[start..]);
            builder.Text(format[start..open]);
            var end = format.IndexOf('}', open);
            builder.Add((end < 0 ? format[open..] : format[open..(end + 1)]) switch
            {
                "{0}" => Kind.PageNumber,
                "{1}" => Kind.PageCount,
                var other => throw new DocumentException($"The page number format contains \"{other}\". Only {{0}} for the page number and {{1}} for the number of pages are possible, such as \"Page {{0}} of {{1}}\"."),
            }, null);
            start = end + 1;
        }
        return builder;
    }

    /// <summary>All of the text without its styles, on one line.</summary>
    internal string PlainText => string.Join(' ', string.Concat(_parts.Select(p => p.Text)).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    internal IReadOnlyList<Inline> Build(BuildContext context, TextStyle style, TextChanges paragraph) => [.. _parts.Select(p =>
    {
        var textStyle = p.Changes.Apply(style);
        var link = context.Use(p.Changes.Link ?? paragraph.Link);
        if (link is not null)
        {
            // The colour of the paragraph is not that of its links, unless all of it is a link.
            var color = p.Changes.Color ?? (p.Changes.Link is null ? paragraph.Color : null) ?? context.Theme.Links;
            textStyle = textStyle with { Color = color.Rgb, IsUnderlined = true };
        }
        return (Inline)(p.Kind switch
        {
            Kind.PageNumber => new PageNumberInline(textStyle) { Link = link },
            Kind.PageCount => new PageCountInline(textStyle) { Link = link },
            _ => new TextInline(p.Text, textStyle) { Link = link },
        });
    })];

    private TextBuilder Add(Kind kind, string? text)
    {
        _parts.Add(new(kind, text, new()));
        return this;
    }

    private TextBuilder Change(Action<TextChanges> change)
    {
        if (_parts.Count == 0) throw new DocumentException("There is no text yet whose style could be changed. Add it first, for example p.Text(\"Total\").Bold().");
        change(_parts[^1].Changes);
        return this;
    }
}

/// <summary>Changes a paragraph or heading.</summary>
public sealed class ParagraphBuilder : IBlockSource
{
    // Relative to the size of ordinary text: size, space above and space below for each heading level.
    private static readonly (double Size, double Before, double After)[] Headings = [(2, 1.8, 0.6), (1.4, 1.4, 0.6), (1.2, 1.2, 0.6), (1.1, 1, 0.6), (1, 0.8, 0.6), (1, 0.8, 0.6)];

    private readonly TextBuilder _text;
    private readonly int _headingLevel;
    private readonly TextChanges _changes = new();
    private HorizontalAlignment _alignment;
    private double? _spaceAfter;
    private bool _keepsWithNext;
    private Wrapping _wrapping;
    private string? _anchor;

    internal ParagraphBuilder(TextBuilder text, int headingLevel) => (_text, _headingLevel) = (text, headingLevel);

    /// <summary>True for headings that have a text.</summary>
    internal bool IsHeading => _headingLevel > 0 && _text.PlainText.Length > 0;

    /// <summary>Makes all of it bold.</summary>
    public ParagraphBuilder Bold() => Change(() => _changes.Bold = true);

    /// <summary>Makes all of it italic.</summary>
    public ParagraphBuilder Italic() => Change(() => _changes.Italic = true);

    /// <summary>Sets the size of the text.</summary>
    /// <param name="points">The size in points.</param>
    public ParagraphBuilder Size(double points) => Change(() => _changes.Size = points);

    /// <summary>Sets the colour of the text.</summary>
    /// <param name="color">The colour.</param>
    public ParagraphBuilder Color(Color color) => Change(() => _changes.Color = color);

    /// <summary>Says that the paragraph is in another language, so that screen readers use the right voice.</summary>
    /// <param name="code">A language code such as "fr" or "fr-FR".</param>
    public ParagraphBuilder Language(string code) => Change(() => _changes.SetLanguage(code));

    /// <summary>Makes all of it a link to a website, an e-mail address or a telephone number.</summary>
    /// <param name="address">An address that starts with "https:", "http:", "mailto:" or "tel:".</param>
    /// <param name="description">What readers show and say about the link, if its text alone does not say enough, such as "more".</param>
    public ParagraphBuilder Link(string address, string? description = null) => Change(() => _changes.SetLink(address, description));

    /// <summary>Makes all of it a link to another place in the document.</summary>
    /// <param name="anchor">The name that <see cref="Anchor"/> gives to the place.</param>
    public ParagraphBuilder LinkTo(string anchor) => Change(() => _changes.SetLinkTo(anchor));

    /// <summary>Gives this place a name, so that links can lead here. Nobody sees the name.</summary>
    /// <param name="name">A name that no other place in the document has, such as "appendix".</param>
    public ParagraphBuilder Anchor(string name) => Change(() => _anchor = TextChanges.CheckAnchor(name, nameof(name)));

    /// <summary>Starts all lines on the left. This is the default.</summary>
    public ParagraphBuilder AlignLeft() => Change(() => _alignment = HorizontalAlignment.Left);

    /// <summary>Centres all lines.</summary>
    public ParagraphBuilder AlignCenter() => Change(() => _alignment = HorizontalAlignment.Center);

    /// <summary>Ends all lines on the right.</summary>
    public ParagraphBuilder AlignRight() => Change(() => _alignment = HorizontalAlignment.Right);

    /// <summary>Sets the space below.</summary>
    /// <param name="space">How much.</param>
    public ParagraphBuilder SpaceAfter(Length space) => Change(() => _spaceAfter = space.NotNegative(nameof(space)));

    /// <summary>Keeps the paragraph on the same page as what follows. Headings always do that.</summary>
    public ParagraphBuilder KeepWithNext() => Change(() => _keepsWithNext = true);

    /// <summary>Keeps the text on one line, except for the line breaks in it. If there is no room for it, saving the document gives an error.</summary>
    public ParagraphBuilder NoWrap() => Change(() => _wrapping = Wrapping.None);

    Block IBlockSource.Build(BuildContext context)
    {
        var (style, unit, before, after) = (context.Style, context.Theme.TextSize, 0.0, context.Theme.ParagraphSpacing.Points);
        if (_headingLevel > 0)
        {
            var heading = Headings[_headingLevel - 1];
            style = style with { Size = heading.Size * unit, Bold = true, Color = _headingLevel == 1 ? context.Theme.Accent.Rgb : style.Color };
            (before, after) = (heading.Before * unit, heading.After * unit);
        }
        Anchor? anchor = null;
        if (context.Anchors is not null && (_anchor is not null || _headingLevel > 0))
        {
            anchor = new(_anchor, _text.PlainText, _headingLevel) { Language = _changes.Language };
            context.Anchors.Add(anchor, _anchor, isEmpty: anchor.Text.Length == 0);
        }
        return new ParagraphBlock(_text.Build(context, _changes.Apply(style), _changes), _alignment, _headingLevel, _wrapping)
        {
            SpaceBefore = before, SpaceAfter = _spaceAfter ?? after, KeepsWithNext = _keepsWithNext, Anchor = anchor,
        };
    }

    private ParagraphBuilder Change(Action change)
    {
        change();
        return this;
    }
}
