using System.Globalization;
using Folikon.Core.Documents;
using Folikon.Core.Formatting;
using Folikon.Layout;
using Folikon.Layout.Columns;
using Folikon.Layout.Text;

namespace Folikon;

/// <summary>Adds the columns of a table that has one row for each item, and totals below them.</summary>
/// <typeparam name="T">The type of the items.</typeparam>
public sealed class TableBuilder<T> : IBlockSource
{
    private readonly record struct TotalRow(string Label, object?[] Values, bool IsBold, TableTotalBuilder Settings);

    private readonly List<T> _rows;
    private readonly List<(TableColumnBuilder Settings, Func<T, object?> Value)> _columns = [];
    private readonly List<TotalRow> _totals = [];

    internal TableBuilder(List<T> rows) => _rows = rows;

    /// <summary>Adds a column.</summary>
    /// <param name="header">The text above the column.</param>
    /// <param name="value">
    /// Finds the value for an item. Null leaves the cell empty. The function can be called several times and must
    /// give the same value each time.
    /// </param>
    public TableColumnBuilder Column(string header, Func<T, object?> value)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(value);
        var column = new TableColumnBuilder(header);
        _columns.Add((column, value));
        return column;
    }

    /// <summary>Adds a row below all others in bold, such as the total amount. It stays on the same page as the last item.</summary>
    /// <param name="label">What the row shows. It takes the columns before the values.</param>
    /// <param name="values">The values for the last columns. They are written like the values above them.</param>
    public TableTotalBuilder Total(string label, params object?[] values) => Add(label, values, isBold: true);

    /// <summary>Adds a row like <see cref="Total"/>, but not in bold, such as the net amount.</summary>
    /// <param name="label">What the row shows. It takes the columns before the values.</param>
    /// <param name="values">The values for the last columns. They are written like the values above them.</param>
    public TableTotalBuilder Subtotal(string label, params object?[] values) => Add(label, values, isBold: false);

    private TableTotalBuilder Add(string label, object?[] values, bool isBold)
    {
        ArgumentNullException.ThrowIfNull(label);
        // A single null means one empty cell, although C# passes it as "no array".
        var total = new TotalRow(label, values ?? [null], isBold, new());
        _totals.Add(total);
        return total.Settings;
    }

    Block IBlockSource.Build(BuildContext context)
    {
        if (_columns.Count == 0) throw new DocumentException("A table has no columns. Add them, for example t.Column(\"Name\", x => x.Name).");
        var bold = context.Style with { Bold = true };
        var header = new TableRow([.. _columns.Select(c => new TableCell(c.Settings.HeaderBlock(bold), Header: HeaderScope.Column))]);
        return new TableBlock([.. _columns.Select(c => c.Settings.ColumnWidth)], [header], new Rows(this, context), [.. _totals.Select(t => BuildTotal(t, context))], FreeTableBuilder.StyleOf(context.Theme))
        {
            SpaceBefore = context.Theme.ParagraphSpacing.Points / 2,
            SpaceAfter = context.Theme.ParagraphSpacing.Points * 1.5,
        };
    }

    private TableRow BuildTotal(TotalRow total, BuildContext context)
    {
        var labelSpan = _columns.Count - total.Values.Length;
        if (labelSpan < 1)
            throw new DocumentException($"The total '{total.Label}' has {total.Values.Length} values, but the table has only {_columns.Count} columns, and its label needs at least one of them. Use fewer values.");
        var style = total.IsBold ? context.Style with { Bold = true } : context.Style;
        var cells = new List<TableCell>
        {
            new(new ParagraphBlock([new TextInline(total.Label, style)], HorizontalAlignment.Right), ColumnSpan: labelSpan, Header: HeaderScope.Row, Background: total.Settings.Fill),
        };
        foreach (var (value, (settings, _)) in total.Values.Zip(_columns.Skip(labelSpan)))
            cells.Add(new(settings.ValueBlock(value, context, style, () => $"the total '{total.Label}'"), Background: total.Settings.Fill));
        return new(cells);
    }

    /// <summary>Makes the cells of a row when they are needed, so that long tables do not fill the memory.</summary>
    private sealed class Rows(TableBuilder<T> table, BuildContext context) : IRowSource
    {
        public int Count => table._rows.Count;

        public TableRow this[int index] => new([.. table._columns.Select(c =>
            new TableCell(c.Settings.ValueBlock(c.Value(table._rows[index]), context, context.Style, () => $"row {index + 1}")))]);
    }
}

/// <summary>Changes a row with a total.</summary>
public sealed class TableTotalBuilder
{
    internal TableTotalBuilder() { }

    internal RgbColor? Fill { get; private set; }

    /// <summary>Fills the row with a colour.</summary>
    /// <param name="color">The colour.</param>
    public TableTotalBuilder Background(Color color)
    {
        Fill = color.Rgb;
        return this;
    }
}

/// <summary>Changes a column of a table. Without a width, text columns share the room that numbers leave.</summary>
public sealed class TableColumnBuilder
{
    private enum Kind { Any, Number, Money, Percent, Date }

    private Kind _kind;
    private int? _decimals;
    private string _currency = "";
    private ColumnWidth? _width;
    private HorizontalAlignment? _alignment;
    private bool _isBold, _staysOnOneLine;

    internal TableColumnBuilder(string header) => Header = header;

    internal string Header { get; }

    internal ColumnWidth ColumnWidth => _width ?? new ColumnWidth.Content(Grows: _kind == Kind.Any);

    /// <summary>Writes the values as numbers with all the decimals they have, on the right.</summary>
    public TableColumnBuilder AsNumber() => Change(() => (_kind, _decimals) = (Kind.Number, null));

    /// <summary>Writes the values as numbers with a fixed number of decimals, on the right, so that they line up.</summary>
    /// <param name="decimals">How many decimals to show. Values with more are rounded.</param>
    public TableColumnBuilder AsNumber(int decimals) => Change(() => (_kind, _decimals) = (Kind.Number, decimals));

    /// <summary>Writes the values as amounts of money, on the right. They are rounded to the decimals of the currency.</summary>
    /// <param name="currency">The code from ISO 4217, such as "EUR".</param>
    public TableColumnBuilder AsMoney(string currency) => SetMoney(currency, null);

    /// <summary>Writes the values as amounts of money with other decimals than usual, such as unit prices below a cent.</summary>
    /// <param name="currency">The code from ISO 4217, such as "EUR".</param>
    /// <param name="decimals">How many decimals to show. Values with more are rounded.</param>
    public TableColumnBuilder AsMoney(string currency, int decimals) => SetMoney(currency, decimals);

    /// <summary>Writes fractions as percentages with all the decimals they have, on the right: 0.055 gives "5,5 %".</summary>
    public TableColumnBuilder AsPercent() => Change(() => (_kind, _decimals) = (Kind.Percent, null));

    /// <summary>Writes fractions as percentages with a fixed number of decimals, on the right, so that they line up.</summary>
    /// <param name="decimals">How many decimals to show. Values with more are rounded.</param>
    public TableColumnBuilder AsPercent(int decimals) => Change(() => (_kind, _decimals) = (Kind.Percent, decimals));

    /// <summary>Writes the values as dates in numbers. This is only needed for values that can be something else.</summary>
    public TableColumnBuilder AsDate() => Change(() => _kind = Kind.Date);

    /// <summary>Sets a fixed width.</summary>
    /// <param name="width">The width.</param>
    public TableColumnBuilder Width(Length width) => Change(() => _width = ColumnSize.Fixed(width).Width);

    /// <summary>Gives the column a share of the width that others leave.</summary>
    /// <param name="weight">A column with 2 is twice as wide as one with 1.</param>
    public TableColumnBuilder Share(double weight) => Change(() => _width = ColumnSize.Share(weight).Width);

    /// <summary>Starts the values on the left.</summary>
    public TableColumnBuilder AlignLeft() => Change(() => _alignment = HorizontalAlignment.Left);

    /// <summary>Centres the values.</summary>
    public TableColumnBuilder AlignCenter() => Change(() => _alignment = HorizontalAlignment.Center);

    /// <summary>Ends the values on the right.</summary>
    public TableColumnBuilder AlignRight() => Change(() => _alignment = HorizontalAlignment.Right);

    /// <summary>Makes the values bold.</summary>
    public TableColumnBuilder Bold() => Change(() => _isBold = true);

    /// <summary>Keeps each value on one line, except for the line breaks in it. If there is no room for it, saving the document gives an error.</summary>
    public TableColumnBuilder NoWrap() => Change(() => _staysOnOneLine = true);

    internal ParagraphBlock HeaderBlock(TextStyle style) => Block(Header, style, Wrapping.Anywhere);

    /// <summary>A cell with a value. Only text may be divided between lines, not numbers or dates.</summary>
    internal ParagraphBlock ValueBlock(object? value, BuildContext context, TextStyle style, Func<string> where) =>
        Block(Format(value, context.Culture, where), _isBold ? style with { Bold = true } : style,
            _staysOnOneLine ? Wrapping.None : value is string ? Wrapping.Anywhere : Wrapping.BetweenWords);

    private ParagraphBlock Block(string text, TextStyle style, Wrapping wrapping) => new([new TextInline(text, style)],
        _alignment ?? (_kind is Kind.Number or Kind.Money or Kind.Percent ? HorizontalAlignment.Right : HorizontalAlignment.Left), wrapping: wrapping);

    /// <param name="value">The value of a cell.</param>
    /// <param name="culture">How numbers and dates are written.</param>
    /// <param name="where">Which cell it is, for error messages.</param>
    private string Format(object? value, CultureFormat culture, Func<string> where)
    {
        if (value is null) return "";
        return _kind switch
        {
            Kind.Number => _decimals is { } d ? culture.Number(Number(), d) : culture.Number(Number()),
            Kind.Money => _decimals is { } d ? culture.Money(Number(), _currency, d) : culture.Money(Number(), _currency),
            Kind.Percent => _decimals is { } d ? culture.Percent(Number(), d) : culture.Percent(Number()),
            Kind.Date => culture.Date(ToDate(value) ?? throw Wrong("a date")),
            _ => value switch
            {
                string text => text,
                decimal or double or float => culture.Plain(Number()),
                _ when ToDate(value) is { } date => culture.Date(date),
                IFormattable other => other.ToString(null, CultureInfo.InvariantCulture),
                // The text of any other object, such as "True" or the name of its type, is not meant for readers.
                _ => throw new DocumentException($"The column '{Header}' has a value of the type {value.GetType().Name} in {where()}, and there is no way to write it. Return a text instead, for example x => x.IsPaid ? \"yes\" : \"no\"."),
            },
        };

        decimal Number() => ToNumber(value) ?? throw Wrong("a number");

        DocumentException Wrong(string expected) => new($"The column '{Header}' expects {expected}, but {where()} has '{Convert.ToString(value, CultureInfo.InvariantCulture)}'. Return {expected}, or null for an empty cell.");
    }

    private static DateOnly? ToDate(object value) => value switch
    {
        DateOnly date => date,
        DateTime date => DateOnly.FromDateTime(date),
        DateTimeOffset date => DateOnly.FromDateTime(date.DateTime),
        _ => null,
    };

    private static decimal? ToNumber(object value) => value switch
    {
        decimal n => n,
        double n => Math.Abs(n) < 7e28 ? (decimal)n : null,
        float n => Math.Abs(n) < 7e28 ? (decimal)n : null,
        sbyte n => n, byte n => n, short n => n, ushort n => n, int n => n, uint n => n, long n => n, ulong n => n,
        _ => null,
    };

    private TableColumnBuilder SetMoney(string currency, int? decimals)
    {
        ArgumentNullException.ThrowIfNull(currency);
        return Change(() => (_kind, _currency, _decimals) = (Kind.Money, currency, decimals));
    }

    private TableColumnBuilder Change(Action change)
    {
        change();
        return this;
    }
}
