using System.Text;
using Folikon.Core.Documents;
using Folikon.Layout.Blocks;
using Folikon.Layout.Columns;
using Folikon.Layout.Pages;
using Folikon.Layout.Text;

namespace Folikon.Layout.Tests.Paging;

/// <summary>Makes documents of all kinds of blocks, nested in each other. The same seed gives the same document.</summary>
internal sealed class RandomDocument(int seed)
{
    private static readonly TextStyle Style = new(Folikon.Layout.Text.FontFamily.BuiltIn, 10, default, "en");
    private readonly Random _random = new(seed);
    private readonly StringBuilder _words = new();
    private int _count;

    /// <summary>All headings so far. They can be anywhere, also in tables and lists.</summary>
    public List<Anchor> Headings { get; } = [];

    /// <summary>All words so far, without spaces.</summary>
    public string Words => _words.ToString();

    public PageTemplate Page()
    {
        var footer = new ParagraphBlock([new PageNumberInline(Style), new TextInline("/", Style), new PageCountInline(Style)], HorizontalAlignment.Right);
        return new(_random.Next(100, 596), _random.Next(100, 843), new(_random.Next(5, 15)), null, null, _random.Next(2) == 0 ? footer : null, 5);
    }

    /// <summary>Up to three sections, whose pages have different widths.</summary>
    public List<Section> Sections()
    {
        var sections = new List<Section>();
        for (var i = _random.Next(1, 4); i > 0; i--)
        {
            var template = Page();
            while (sections.Exists(s => Math.Abs(s.Template.Width - template.Width) < 1)) template = Page();
            sections.Add(new(new StackBlock(Blocks(8, depth: 0)), template));
        }
        return sections;
    }

    public List<Block> Blocks(int most, int depth) => [.. Enumerable.Range(0, _random.Next(1, most + 1)).Select(_ => Next(depth))];

    private Block Next(int depth) => _random.Next(depth > 2 ? 3 : 10) switch
    {
        0 => Text(_random.Next(1, 5), keepsWithNext: true),
        1 => new StackBlock([Text(_random.Next(0, 3)), new SpacerBlock(_random.Next(30))]),
        2 or 3 => Text(_random.Next(1, 60)),
        4 => new BoxBlock(new StackBlock(Blocks(3, depth + 1)), new() { Padding = new(_random.Next(3) == 0 ? _random.Next(25) : _random.Next(6)), BorderWidth = _random.Next(2), Background = new(250, 240, 200) }),
        5 => new KeepTogetherBlock(new StackBlock(Blocks(3, depth + 1))),
        6 when depth == 0 => new PageBreakBlock(),
        6 or 7 => new RowBlock([.. Enumerable.Range(0, _random.Next(1, 3)).Select(_ =>
            new RowItem(_random.Next(2) == 0 ? new ColumnWidth.Share(_random.Next(1, 4)) : new ColumnWidth.Content(), new StackBlock(Blocks(3, depth + 1))))], _random.Next(8)),
        8 => Table(depth),
        _ => List(depth),
    };

    private ListBlock List(int depth) => new([.. Enumerable.Range(0, _random.Next(0, 6)).Select(_ =>
    {
        // The label is read before the content.
        IReadOnlyList<Inline> label = [new TextInline(_random.Next(5) == 0 ? "" : Word(), Style)];
        return new ListItem(_random.Next(3) == 0 ? new StackBlock(Blocks(3, depth + 1)) : Text(_random.Next(0, 40)), label);
    })], ListNumbering.None, Style.Size, _random.Next(5)) { SpaceBefore = _random.Next(5), SpaceAfter = _random.Next(5) };

    private TableBlock Table(int depth)
    {
        var columns = _random.Next(1, 4);
        // The words must be made in reading order: header, rows, totals.
        TableRow Row(HeaderScope? header, int words) => new([.. Enumerable.Range(0, columns).Select(_ => new TableCell(Text(_random.Next(0, words)), Header: header))]);
        var top = Row(HeaderScope.Column, 3);
        var rows = new List<TableRow>();
        for (var i = _random.Next(0, 15); i > 0; i--)
        {
            if (columns > 1 && _random.Next(4) == 0)
            {
                rows.Add(new([new(Text(_random.Next(8)), RowSpan: 2), .. Enumerable.Range(1, columns - 1).Select(_ => new TableCell(Text(_random.Next(5))))]));
                rows.Add(new([new(new StackBlock(Blocks(2, depth + 1)), ColumnSpan: columns - 1)]));
            }
            else rows.Add(Row(null, _random.Next(6) == 0 ? 80 : 6));
        }
        return new([.. Enumerable.Range(0, columns).Select(_ => _random.Next(2) == 0 ? (ColumnWidth)new ColumnWidth.Content() : new ColumnWidth.Share(1))],
            [top], new RowList(rows), _random.Next(2) == 0 ? [Row(null, 4)] : [], new TableStyle { CellPadding = new(_random.Next(3)), RowLine = 0.5 }) { SpaceBefore = 3, SpaceAfter = 3 };
    }

    private ParagraphBlock Text(int words, bool keepsWithNext = false)
    {
        var text = string.Join(" ", Enumerable.Range(0, words).Select(_ => Word()));
        var heading = words > 0 && _random.Next(6) == 0 ? new Anchor($"heading {Headings.Count}", text, 1) : null;
        if (heading is not null) Headings.Add(heading);
        return new([new TextInline(text, Style with { Size = _random.Next(6, 13) })], (HorizontalAlignment)_random.Next(3), heading?.HeadingLevel ?? 0) { KeepsWithNext = keepsWithNext, SpaceAfter = _random.Next(6), Anchor = heading };
    }

    /// <summary>Words such as "xbca", which contain no ligature and no place where a line could end.</summary>
    private string Word()
    {
        const string letters = "abcdeghkmnopqrsuvwyz";
        var word = "x";
        for (var rest = ++_count; rest > 0; rest /= letters.Length) word += letters[rest % letters.Length];
        _words.Append(word);
        return word;
    }
}
