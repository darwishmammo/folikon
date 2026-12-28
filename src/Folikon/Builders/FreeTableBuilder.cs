using Folikon.Core.Documents;
using Folikon.Layout;
using Folikon.Layout.Columns;
using Folikon.Layout.Text;

namespace Folikon;

/// <summary>Adds the rows of a table cell by cell.</summary>
public sealed class FreeTableBuilder : IBlockSource
{
    private readonly DocumentSettings _settings;
    private readonly List<FreeRowBuilder> _header = [], _body = [], _totals = [];
    private IReadOnlyList<ColumnSize>? _columns;

    internal FreeTableBuilder(DocumentSettings settings) => _settings = settings;

    /// <summary>Sets the width of all columns. Without it, they follow their content.</summary>
    /// <param name="sizes">The sizes from left to right.</param>
    public FreeTableBuilder Columns(params ColumnSize[] sizes)
    {
        _columns = Given.List(sizes, nameof(sizes));
        return this;
    }

    /// <summary>Adds a row to the header, which is repeated on every page. A table needs a header, or a header cell in each row.</summary>
    /// <param name="cells">Adds the cells from left to right.</param>
    public FreeRowBuilder HeaderRow(Action<FreeRowBuilder> cells) => Add(_header, cells, HeaderScope.Column, isBold: true);

    /// <summary>Adds a row. This has to come before the totals.</summary>
    /// <param name="cells">Adds the cells from left to right, except where a cell from above reaches into the row.</param>
    public FreeRowBuilder Row(Action<FreeRowBuilder> cells) => _totals.Count == 0
        ? Add(_body, cells, null, isBold: false)
        : throw new DocumentException("A table has a row after its totals, which are always at the bottom. Add the row before them, or use t.SubtotalRow for a row between two totals.");

    /// <summary>Adds a row like <see cref="TotalRow"/>, but not in bold, such as the net amount.</summary>
    /// <param name="cells">Adds the cells from left to right.</param>
    public FreeRowBuilder SubtotalRow(Action<FreeRowBuilder> cells) => Add(_totals, cells, null, isBold: false);

    /// <summary>Adds a row below all others in bold. Its first cell is its header.</summary>
    /// <param name="cells">Adds the cells from left to right.</param>
    public FreeRowBuilder TotalRow(Action<FreeRowBuilder> cells) => Add(_totals, cells, null, isBold: true);

    Block IBlockSource.Build(BuildContext context)
    {
        var first = _header.Concat(_body).Concat(_totals).FirstOrDefault() ?? throw new DocumentException("A table has no rows. Add them, for example t.Row(r => r.Cell(\"Text\")).");
        foreach (var row in _totals) row.MakeFirstCellHeader();
        return new TableBlock([.. (_columns ?? [.. Enumerable.Repeat(ColumnSize.Content, first.ColumnCount)]).Select(c => c.Width)],
            [.. _header.Select(r => r.Build(context))], new RowList([.. _body.Select(r => r.Build(context))]), [.. _totals.Select(r => r.Build(context))], StyleOf(context.Theme))
        {
            SpaceBefore = context.Theme.ParagraphSpacing.Points / 2,
            SpaceAfter = context.Theme.ParagraphSpacing.Points * 1.5,
        };
    }

    internal static TableStyle StyleOf(Theme theme)
    {
        double vertical = 0.4 * theme.TextSize, horizontal = 0.6 * theme.TextSize;
        return new()
        {
            CellPadding = new(vertical, horizontal, vertical, horizontal),
            HeaderBackground = theme.TableHeader.Rgb,
            HeaderLine = 0.75,
            HeaderLineColor = theme.StrongLines.Rgb,
            RowLine = 0.5,
            RowLineColor = theme.Lines.Rgb,
        };
    }

    private FreeRowBuilder Add(List<FreeRowBuilder> rows, Action<FreeRowBuilder> cells, HeaderScope? header, bool isBold)
    {
        ArgumentNullException.ThrowIfNull(cells);
        var row = new FreeRowBuilder(_settings, header, isBold);
        cells(row);
        rows.Add(row);
        return row;
    }
}

/// <summary>Adds the cells of a row from left to right.</summary>
public sealed class FreeRowBuilder
{
    private readonly DocumentSettings _settings;
    private readonly HeaderScope? _header;
    private readonly bool _isBold;
    private readonly List<FreeCellBuilder> _cells = [];

    internal FreeRowBuilder(DocumentSettings settings, HeaderScope? header, bool isBold) => (_settings, _header, _isBold) = (settings, header, isBold);

    internal int ColumnCount => _cells.Sum(c => c.ColumnSpan);

    /// <summary>Adds a cell with text.</summary>
    /// <param name="text">The text, or null for an empty cell.</param>
    public FreeCellBuilder Cell(string? text) => Add(new(text, null, _header, _isBold));

    /// <summary>Adds a cell with any content.</summary>
    /// <param name="content">Adds the content.</param>
    public FreeCellBuilder Cell(Action<ContainerBuilder> content) => Add(new(null, new ContainerBuilder(_settings, null).Nested("a table", content), _header, _isBold));

    internal void MakeFirstCellHeader()
    {
        if (_cells.Count > 0) _cells[0].RowHeader();
    }

    internal TableRow Build(BuildContext context) => new([.. _cells.Select(c => c.Build(context))]);

    private FreeCellBuilder Add(FreeCellBuilder cell)
    {
        _cells.Add(cell);
        return cell;
    }
}

/// <summary>Changes a cell.</summary>
public sealed class FreeCellBuilder
{
    private readonly string? _text;
    private readonly ContainerBuilder? _content;
    private HeaderScope? _header;
    private bool _isBold;
    private int _rowSpan = 1;
    private Color? _background;
    private HorizontalAlignment _horizontal;
    private VerticalAlignment _vertical;
    private Wrapping _wrapping;

    internal FreeCellBuilder(string? text, ContainerBuilder? content, HeaderScope? header, bool isBold) => (_text, _content, _header, _isBold) = (text, content, header, isBold);

    internal int ColumnSpan { get; private set; } = 1;

    /// <summary>Makes the cell cover several columns or rows. Leave out the cells that it covers.</summary>
    /// <param name="columns">How many columns.</param>
    /// <param name="rows">How many rows.</param>
    public FreeCellBuilder Span(int columns = 1, int rows = 1)
    {
        const int most = 1000;
        if (columns is < 1 or > most) throw new ArgumentOutOfRangeException(nameof(columns), columns, $"A cell can cover 1 to {most} columns.");
        ArgumentOutOfRangeException.ThrowIfLessThan(rows, 1);
        (ColumnSpan, _rowSpan) = (columns, rows);
        return this;
    }

    /// <summary>Says that the cell is the header of its row. Screen readers then read it together with the other cells.</summary>
    public FreeCellBuilder RowHeader() => Change(() => _header ??= HeaderScope.Row);

    /// <summary>Fills the cell with a colour.</summary>
    /// <param name="color">The colour.</param>
    public FreeCellBuilder Background(Color color) => Change(() => _background = color);

    /// <summary>Makes text bold.</summary>
    public FreeCellBuilder Bold() => Change(() => _isBold = true);

    /// <summary>Centres text.</summary>
    public FreeCellBuilder AlignCenter() => Change(() => _horizontal = HorizontalAlignment.Center);

    /// <summary>Ends text on the right.</summary>
    public FreeCellBuilder AlignRight() => Change(() => _horizontal = HorizontalAlignment.Right);

    /// <summary>Keeps text on one line, except for the line breaks in it. If there is no room for it, saving the document gives an error.</summary>
    public FreeCellBuilder NoWrap() => Change(() => _wrapping = Wrapping.None);

    /// <summary>Centres the content vertically if another cell is higher.</summary>
    public FreeCellBuilder AlignMiddle() => Change(() => _vertical = VerticalAlignment.Middle);

    /// <summary>Puts the content at the bottom if another cell is higher.</summary>
    public FreeCellBuilder AlignBottom() => Change(() => _vertical = VerticalAlignment.Bottom);

    internal TableCell Build(BuildContext context)
    {
        var style = _isBold ? context.Style with { Bold = true } : context.Style;
        Block content = _content is null ? new ParagraphBlock([new TextInline(_text, style)], _horizontal, wrapping: _wrapping) : _content.Build(context with { Style = style });
        return new(content, ColumnSpan, _rowSpan, _header, _vertical, _background?.Rgb);
    }

    private FreeCellBuilder Change(Action change)
    {
        change();
        return this;
    }
}
