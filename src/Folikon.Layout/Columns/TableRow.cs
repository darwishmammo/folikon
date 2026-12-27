using Folikon.Core.Documents;
using Folikon.Layout.Blocks;

namespace Folikon.Layout.Columns;

/// <summary>A cell of a table.</summary>
/// <param name="Content">What it contains.</param>
/// <param name="ColumnSpan">How many columns it covers.</param>
/// <param name="RowSpan">How many rows it covers.</param>
/// <param name="Header">Set if it is the header of its column or row.</param>
/// <param name="Alignment">Where the content is if the row is higher.</param>
/// <param name="Background">Replaces the background of its row.</param>
internal sealed record TableCell(Block Content, int ColumnSpan = 1, int RowSpan = 1, HeaderScope? Header = null,
    VerticalAlignment Alignment = VerticalAlignment.Top, RgbColor? Background = null);

/// <summary>The cells that start in a row. Places covered by cells from rows above are left out.</summary>
internal sealed record TableRow(IReadOnlyList<TableCell> Cells);

/// <summary>Rows that are made when they are needed and not kept, so that long tables do not fill the memory.</summary>
internal interface IRowSource
{
    int Count { get; }

    /// <summary>Can be asked for the same row several times and must then return the same content.</summary>
    TableRow this[int index] { get; }
}

/// <summary>Rows that already exist.</summary>
internal sealed class RowList(IReadOnlyList<TableRow> rows) : IRowSource
{
    public int Count => rows.Count;

    public TableRow this[int index] => rows[index];
}

/// <summary>How a table looks. All sizes are in points.</summary>
internal sealed record TableStyle
{
    public Edges CellPadding { get; init; }
    public RgbColor? HeaderBackground { get; init; }

    /// <summary>The thickness of the line below the header and above totals.</summary>
    public double HeaderLine { get; init; }

    /// <summary>The thickness of the line below each row.</summary>
    public double RowLine { get; init; }

    public RgbColor HeaderLineColor { get; init; }

    public RgbColor RowLineColor { get; init; }

    /// <summary>The background of every second row.</summary>
    public RgbColor? AlternateBackground { get; init; }
}
