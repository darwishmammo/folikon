using System.Globalization;
using Folikon.Core.Documents;
using Folikon.Layout;
using Folikon.Layout.Blocks;
using Folikon.Layout.Text;

namespace Folikon;

/// <summary>What stands before the items of a list.</summary>
public enum ListStyle
{
    /// <summary>Bullets or numbers, depending on the list. They change with each list inside another: • – · and 1. a) i.</summary>
    Automatic,

    /// <summary>A dot: •</summary>
    Bullets,

    /// <summary>A dash: –</summary>
    Dashes,

    /// <summary>Numbers: 1. 2. 3.</summary>
    Numbers,

    /// <summary>Letters: a) b) c). After z) comes aa).</summary>
    Letters,

    /// <summary>Roman numbers: i. ii. iii.</summary>
    Roman,
}

/// <summary>Adds the items of a list, and changes how it looks.</summary>
public sealed class ListBuilder : IBlockSource
{
    private static readonly (int Value, string Letters)[] RomanNumbers =
        [(1000, "m"), (900, "cm"), (500, "d"), (400, "cd"), (100, "c"), (90, "xc"), (50, "l"), (40, "xl"), (10, "x"), (9, "ix"), (5, "v"), (4, "iv"), (1, "i")];

    private readonly DocumentSettings _settings;
    private readonly bool _isNumbered;
    private readonly List<ContainerBuilder> _items = [];
    private ListStyle _style;
    private int? _start;
    private double? _itemSpacing;

    internal ListBuilder(DocumentSettings settings, bool isNumbered) => (_settings, _isNumbered) = (settings, isNumbered);

    /// <summary>Adds an item with one paragraph.</summary>
    /// <param name="text">The text. If it is null, only the label appears.</param>
    public ListBuilder Item(string? text) => Item(i => i.Paragraph(text));

    /// <summary>Adds an item that can contain anything, such as paragraphs and other lists.</summary>
    /// <param name="content">Adds the content of the item.</param>
    public ListBuilder Item(Action<ContainerBuilder> content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var item = new ContainerBuilder(_settings, "a list");
        _settings.Fill(item, content);
        _items.Add(item);
        return this;
    }

    /// <summary>Sets what stands before the items.</summary>
    /// <param name="style">The kind of bullets or numbers.</param>
    public ListBuilder Style(ListStyle style)
    {
        if (!Enum.IsDefined(style)) throw new ArgumentOutOfRangeException(nameof(style), style, "Use one of the styles in ListStyle.");
        CheckStart(_start, style);
        _style = style;
        return this;
    }

    /// <summary>Sets the number of the first item, for example to continue an earlier list.</summary>
    /// <param name="number">The number, also for letters: 3 is c). Only <see cref="ListStyle.Numbers"/> can start at 0.</param>
    public ListBuilder StartAt(int number)
    {
        CheckStart(number, _style);
        _start = number;
        return this;
    }

    /// <summary>Sets the space between the items, also in lists inside this one. Without it, it is that of the theme.</summary>
    /// <param name="space">How much.</param>
    public ListBuilder ItemSpacing(Length space)
    {
        _itemSpacing = space.NotNegative(nameof(space));
        return this;
    }

    Block IBlockSource.Build(BuildContext context)
    {
        var isNumbered = _style == ListStyle.Automatic ? _isNumbered : _style is ListStyle.Numbers or ListStyle.Letters or ListStyle.Roman;
        if (_start is not null && !isNumbered) throw new DocumentException("StartAt is only possible for lists with numbers, letters or Roman numbers. Use NumberedList, or leave StartAt out.");

        var spacing = _itemSpacing ?? context.Theme.ListItemSpacing.Points;
        // Paragraphs inside an item are as close as the items, so that it is clear what belongs together.
        var inner = context with
        {
            Theme = context.Theme with { ParagraphSpacing = spacing, ListItemSpacing = spacing },
            BulletDepth = context.BulletDepth + (isNumbered ? 0 : 1),
            NumberDepth = context.NumberDepth + (isNumbered ? 1 : 0),
        };
        var (label, numbering) = LabelsFor(isNumbered ? context.NumberDepth : context.BulletDepth, isNumbered);
        var start = _start ?? 1;
        return new ListBlock([.. _items.Select((item, i) => new ListItem(item.Build(inner), [new TextInline(label((long)start + i), context.Style)]))], numbering, context.Style.Size, spacing)
        {
            SpaceAfter = context.Theme.ParagraphSpacing.Points,
        };
    }

    private (Func<long, string> Label, ListNumbering Numbering) LabelsFor(int depth, bool isNumbered)
    {
        var style = _style != ListStyle.Automatic ? _style : (depth % 3, isNumbered) switch
        {
            (0, true) => ListStyle.Numbers,
            (1, true) => ListStyle.Letters,
            (_, true) => ListStyle.Roman,
            (0, _) => ListStyle.Bullets,
            (1, _) => ListStyle.Dashes,
            _ => ListStyle.Automatic,
        };
        return style switch
        {
            ListStyle.Bullets => (_ => "•", ListNumbering.Disc),
            ListStyle.Dashes => (_ => "–", ListNumbering.None),
            ListStyle.Numbers => (n => string.Create(CultureInfo.InvariantCulture, $"{n}."), ListNumbering.Decimal),
            ListStyle.Letters => (n => $"{Letters(n)})", ListNumbering.LowerAlpha),
            ListStyle.Roman => (n => $"{Roman(n)}.", ListNumbering.LowerRoman),
            _ => (_ => "·", ListNumbering.None),
        };
    }

    private static void CheckStart(int? number, ListStyle style)
    {
        if (number < (style == ListStyle.Numbers ? 0 : 1))
            throw new ArgumentOutOfRangeException(nameof(number), number, "A list starts at 1 or later. To start at 0, first set Style(ListStyle.Numbers), because letters and Roman numbers have no 0.");
    }

    /// <summary>1 is a, 26 is z, 27 is aa.</summary>
    private static string Letters(long number)
    {
        var text = "";
        for (; number > 0; number = (number - 1) / 26) text = (char)('a' + (number - 1) % 26) + text;
        return text;
    }

    private static string Roman(long number)
    {
        // Larger numbers would need lines over the letters.
        if (number > 3999) return number.ToString(CultureInfo.InvariantCulture);
        var text = "";
        foreach (var (value, letters) in RomanNumbers)
            for (; number >= value; number -= value) text += letters;
        return text;
    }
}
