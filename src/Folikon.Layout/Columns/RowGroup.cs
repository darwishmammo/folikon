using System.Globalization;
using Folikon.Core.Documents;
using Folikon.Layout.Blocks;

namespace Folikon.Layout.Columns;

/// <summary>Rows that belong together because of cells that cover several of them. Most groups are a single row.</summary>
internal sealed class RowGroup
{
    private const double Unlimited = 1e9;

    /// <summary>A cell with its place: the first row and column it covers, counted within the group.</summary>
    private readonly record struct PlacedCell(int Row, int Column, TableCell Cell);

    /// <summary>What a group has in common with its parts on other pages.</summary>
    private sealed class Origin(PlacedCell[] cells, int rowCount)
    {
        private StructureElement[]? _rows;

        public void AddStructure(StructureElement section)
        {
            if (_rows is not null) return;
            _rows = new StructureElement[rowCount];
            for (var r = 0; r < rowCount; r++)
            {
                var row = _rows[r] = section.AddChild(StructureType.TableRow);
                foreach (var (cellRow, _, cell) in cells)
                {
                    if (cellRow != r) continue;
                    var element = row.AddChild(cell.Header is null ? StructureType.Cell : StructureType.HeaderCell);
                    (element.ColumnSpan, element.RowSpan, element.Scope) = (cell.ColumnSpan, cell.RowSpan, cell.Header ?? HeaderScope.Column);
                    cell.Content.AddStructure(element);
                }
            }
        }

        public void CloseStructure()
        {
            foreach (var row in _rows ?? []) row.Close();
        }
    }

    private readonly PlacedCell[] _cells;
    private readonly int _rowCount;
    private readonly Origin _origin;

    /// <summary>True for a single row in which each cell covers one column, as in nearly all tables.</summary>
    private readonly bool _isSimple;

    private RowGroup(PlacedCell[] cells, int rowCount, int firstRow, int endRow, Origin? origin)
    {
        (_cells, _rowCount, FirstRow, EndRow, _origin) = (cells, rowCount, firstRow, endRow, origin ?? new(cells, rowCount));
        _isSimple = rowCount == 1;
        for (var i = 0; i < cells.Length && _isSimple; i++) _isSimple = cells[i].Column == i && cells[i].Cell is { ColumnSpan: 1, RowSpan: 1 };
    }

    /// <summary>The number of the first row in the table, from 0.</summary>
    public int FirstRow { get; }

    /// <summary>The number of the row after the last one.</summary>
    public int EndRow { get; }

    public bool HasHeader => Array.Exists(_cells, c => c.Cell.Header is not null);

    /// <summary>Reads the next rows up to the end of the last cell that covers several of them.</summary>
    /// <param name="rows">All rows.</param>
    /// <param name="first">Where to start.</param>
    /// <param name="columns">The number of columns of the table.</param>
    /// <param name="takesAll">True for headers and totals, which are never divided.</param>
    /// <param name="rowName">What to call a row in error messages.</param>
    public static RowGroup Read(IRowSource rows, int first, int columns, bool takesAll, string rowName)
    {
        IReadOnlyList<TableCell>? firstCells = rows.Count > first ? rows[first].Cells : null;
        if (!takesAll && firstCells?.Count == columns && firstCells.All(c => c is { ColumnSpan: 1, RowSpan: 1 }))
        {
            var simple = new PlacedCell[columns];
            for (var i = 0; i < simple.Length; i++) simple[i] = new(0, i, firstCells[i]);
            return new(simple, 1, first, first + 1, null);
        }

        var cells = new List<PlacedCell>();
        // For each column, how many of the next rows are covered from above, and by a cell of which row.
        var covered = new (int Rows, int From)[columns];
        var row = first;
        for (; row < rows.Count && (row == first || takesAll || covered.Any(c => c.Rows > 0)); row++)
        {
            var current = row == first ? firstCells! : rows[row].Cells;
            // PDF/UA asks for the same number of columns in each row, and this one would have none.
            if (current.Count == 0 && row > first)
                throw new DocumentException($"{rowName} {row + 1} of the table has no cells of its own, because cells from rows above cover all of it. Screen readers cannot find their way in such a table. Leave this row out, and let the cells above it cover one row less.");
            var width = covered.Count(c => c.Rows > 0) + current.Sum(c => c.ColumnSpan);
            if (width != columns)
                throw new DocumentException($"{rowName} {row + 1} of the table fills {width} of {columns} columns, counting cells from rows above that reach into it. Every row must fill all columns; use empty cells or cells that span several columns.");

            var starting = new List<(int Column, TableCell Cell)>();
            var column = 0;
            foreach (var cell in current)
            {
                while (column < columns && covered[column].Rows > 0) column++;
                for (var c = column; c < column + cell.ColumnSpan; c++)
                    if (c >= columns || covered[c].Rows > 0) throw new DocumentException($"{rowName} {row + 1} of the table has a cell that overlaps one from a row above. Change the spans of these cells.");
                starting.Add((column, cell));
                column += cell.ColumnSpan;
            }
            for (var c = 0; c < columns; c++) covered[c].Rows = Math.Max(0, covered[c].Rows - 1);
            foreach (var (start, cell) in starting)
            {
                cells.Add(new(row - first, start, cell));
                for (var c = start; c < start + cell.ColumnSpan; c++) covered[c] = (cell.RowSpan - 1, row);
            }
        }
        if (covered.FirstOrDefault(c => c.Rows > 0) is { Rows: > 0 } open)
            throw new DocumentException($"{rowName} {open.From + 1} of the table has a cell that also covers {open.Rows + row - 1 - open.From} rows below it, but there are only {row - 1 - open.From}. Make the cell span fewer rows.");
        return new([.. cells], row - first, first, row, null);
    }

    /// <summary>Tells the solver how wide the cells want to be. Cells over several columns come second.</summary>
    public void Measure(WidthNeeds[] needs, Dictionary<(int Column, int Span), WidthNeeds> spanning, Edges padding, LayoutContext context)
    {
        foreach (var (_, column, cell) in _cells)
        {
            var need = cell.Content.MeasureWidth(context);
            need = new(need.Least + padding.Horizontal, need.Comfortable + padding.Horizontal, need.Full + padding.Horizontal);
            if (cell.ColumnSpan == 1) needs[column] = Larger(needs[column], need);
            else spanning[(column, cell.ColumnSpan)] = Larger(spanning.GetValueOrDefault((column, cell.ColumnSpan)), need);
        }

        static WidthNeeds Larger(WidthNeeds a, WidthNeeds b) => new(Math.Max(a.Least, b.Least), Math.Max(a.Comfortable, b.Comfortable), Math.Max(a.Full, b.Full));
    }

    /// <summary>Called before the first part of the group is drawn.</summary>
    public void AddStructure(StructureElement section) => _origin.AddStructure(section);

    /// <summary>Called after the last part of the group is drawn. The rows then do not have to wait in memory for the end of the document.</summary>
    public void CloseStructure() => _origin.CloseStructure();

    /// <summary>Lays out all rows below each other, as high as they need to be.</summary>
    /// <param name="widths">The widths of the columns.</param>
    /// <param name="padding">The space around the content of each cell.</param>
    /// <param name="context">What all blocks need.</param>
    /// <param name="room">
    /// The height that there is. If the rows need more, only this is certain: their height is more than the room, and the rows
    /// that end within the room are as they should be. The rest of long content is not laid out, because that would take
    /// longer and longer for each page.
    /// </param>
    public LaidOutRows LayOut(double[] widths, Edges padding, LayoutContext context, double room = Unlimited)
    {
        if (_isSimple) return LayOutSimple(widths, padding, context, room);
        var parts = _cells.Select(c => WholeContent(c.Cell, WidthOf(c, widths) - padding.Horizontal, room, context)).ToList();
        var heights = new double[_rowCount];
        foreach (var span in _cells.Select(c => c.Cell.RowSpan).Distinct().Order())
        {
            foreach (var (i, (row, _, cell)) in _cells.Index().Where(c => c.Item.Cell.RowSpan == span))
            {
                // If a cell needs more than its rows have, the last one of them gets higher.
                var missing = parts[i].Height + padding.Vertical - heights.AsSpan(row, span).ToArray().Sum();
                if (missing > 0) heights[row + span - 1] += missing;
            }
        }
        return Arrange(parts, heights, widths, padding);
    }

    /// <summary>The content of a cell, or something higher than the room if it is too high for it.</summary>
    private static Fragment WholeContent(TableCell cell, double width, double room, LayoutContext context)
    {
        if (room >= Unlimited) return cell.Content.Place(new(width, Unlimited, IsFresh: true), context).Part!;
        // The room is not fresh, so that nothing is divided or refused here. Space is cut off at the end, and that must not make it fit.
        var limit = Math.Max(0, room) + 1;
        return cell.Content.Place(new(width, limit, IsFresh: false), context) is { Part: { } whole, Rest: null } ? whole : new EmptyFragment(limit);
    }

    private LaidOutRows LayOutSimple(double[] widths, Edges padding, LayoutContext context, double room)
    {
        var (parts, height) = (new Fragment[_cells.Length], 0.0);
        for (var i = 0; i < parts.Length; i++)
        {
            parts[i] = WholeContent(_cells[i].Cell, widths[i] - padding.Horizontal, room, context);
            var missing = parts[i].Height + padding.Vertical - height;
            if (missing > 0) height += missing;
        }
        var (cells, left) = (new LaidOutCell[parts.Length], 0.0);
        for (var i = 0; i < cells.Length; left += widths[i++]) cells[i] = new(left, 0, widths[i], height, FirstRow, _cells[i].Cell, parts[i]);
        return new(cells, [height], padding);
    }

    /// <summary>Divides a group that is taller than a page: between two rows if possible, otherwise inside the first one.</summary>
    public (LaidOutRows Part, RowGroup Remaining) Divide(LaidOutRows whole, double height, double[] widths, Edges padding, LayoutContext context)
    {
        var heights = whole.RowHeights;
        var rows = 0;
        for (var used = heights[0]; used <= height + Space.Tolerance && rows < _rowCount - 1; used += heights[rows]) rows++;

        var parts = new List<Fragment>();
        var here = new List<PlacedCell>();
        var later = new List<PlacedCell>();
        foreach (var (i, placed) in _cells.Index())
        {
            var (row, _, cell) = placed;
            var end = row + cell.RowSpan;
            if (rows > 0 && end <= rows)
            {
                here.Add(placed);
                parts.Add(whole.ContentOf(i));
            }
            else if (rows > 0 ? row >= rows : row > 0) later.Add(placed with { Row = row - rows });
            else
            {
                // The cell reaches into the next page.
                var room = rows > 0 ? heights.AsSpan(row, rows - row).ToArray().Sum() : height;
                var (part, rest) = PlaceContent(placed, room - padding.Vertical, isFresh: rows == 0, widths, padding, context);
                here.Add(rows > 0 ? placed with { Cell = cell with { RowSpan = rows - row } } : placed with { Cell = cell with { RowSpan = 1 } });
                parts.Add(part ?? new EmptyFragment(0));
                later.Add(placed with { Row = 0, Cell = cell with { RowSpan = end - Math.Max(rows, row), Content = rest ?? new SpacerBlock(0) } });
            }
        }
        if (rows == 0 && parts.TrueForAll(p => p.Height == 0))
        {
            // Without this check, a page with only the padding of the row would be followed by the next one, and so on without end.
            throw new DocumentException(string.Create(CultureInfo.InvariantCulture,
                $"There is no room for row {FirstRow + 1} of the table. It needs {LayOut(widths, padding, context).Height:0.#} points of height, but below the header there are only {height:0.#} points. Use a header with fewer lines, or make more room on the page."));
        }
        double[] partHeights = rows > 0 ? heights[..rows] : [parts.Max(p => p.Height) + padding.Vertical];
        var first = new RowGroup([.. here], partHeights.Length, FirstRow, EndRow, _origin).Arrange(parts, partHeights, widths, padding);
        return (first, new([.. later], _rowCount - rows, FirstRow + rows, EndRow, _origin));
    }

    private static Placement PlaceContent(PlacedCell placed, double height, bool isFresh, double[] widths, Edges padding, LayoutContext context) =>
        placed.Cell.Content.Place(new(WidthOf(placed, widths) - padding.Horizontal, Math.Max(0, height), isFresh), context);

    private static double WidthOf(PlacedCell placed, double[] widths) => widths.AsSpan(placed.Column, placed.Cell.ColumnSpan).ToArray().Sum();

    private LaidOutRows Arrange(List<Fragment> parts, double[] heights, double[] widths, Edges padding)
    {
        var cells = _cells.Select((c, i) => new LaidOutCell(widths.AsSpan(0, c.Column).ToArray().Sum(), heights.AsSpan(0, c.Row).ToArray().Sum(),
            widths.AsSpan(c.Column, c.Cell.ColumnSpan).ToArray().Sum(), heights.AsSpan(c.Row, c.Cell.RowSpan).ToArray().Sum(), FirstRow + c.Row, c.Cell, parts[i])).ToArray();
        return new(cells, heights, padding);
    }
}

/// <summary>A cell with its place in points, counted from the top left corner of its group.</summary>
internal readonly record struct LaidOutCell(double X, double Y, double Width, double Height, int TableRow, TableCell Cell, Fragment Content);

/// <summary>Rows that are ready to be drawn.</summary>
internal sealed class LaidOutRows(LaidOutCell[] cells, double[] rowHeights, Edges padding)
{
    public double[] RowHeights => rowHeights;
    public double Height { get; } = rowHeights.Sum();
    public double Width { get; } = cells.Max(c => c.X + c.Width);

    /// <summary>How far the first line of the first cell stands below the top.</summary>
    public double? FirstBaseline => cells[0].Content.FirstBaseline + OffsetOf(cells[0]);

    public IEnumerable<Fragment> Contents => cells.Select(c => c.Content);

    public Fragment ContentOf(int cell) => cells[cell].Content;

    /// <param name="page">Where to draw.</param>
    /// <param name="x">The left edge.</param>
    /// <param name="y">The top edge.</param>
    /// <param name="backgroundOf">The background of a table row.</param>
    /// <param name="line">The thickness of the line below each cell.</param>
    /// <param name="color">The colour of the lines.</param>
    public void Draw(PageCanvas page, double x, double y, Func<int, RgbColor?> backgroundOf, double line, RgbColor color)
    {
        var areas = new AreaFiller(page, x, y);
        foreach (var c in cells) areas.Add(c.X, c.Y, c.Width, c.Height, c.Cell.Background ?? backgroundOf(c.TableRow));
        areas.Finish();
        if (line > 0)
        {
            foreach (var c in IsInOrder() ? cells : (IEnumerable<LaidOutCell>)cells.OrderBy(c => c.Y + c.Height).ThenBy(c => c.X))
            {
                // A row without content or padding has no height, and then no room for a line either.
                var thickness = Math.Min(line, c.Height);
                if (c.Height > 0) areas.Add(c.X, c.Y + c.Height - thickness, c.Width, thickness, color);
            }
            areas.Finish();
        }
        foreach (var cell in cells) cell.Content.Draw(page, x + cell.X + padding.Left, y + cell.Y + OffsetOf(cell));
    }

    /// <summary>The distance between the top of a cell and its content.</summary>
    private double OffsetOf(LaidOutCell cell) => padding.Top + cell.Cell.Alignment.OffsetIn(Math.Max(0, cell.Height - padding.Vertical - cell.Content.Height));

    /// <summary>True if the lower edges already come from top to bottom and from left to right, as in a single row.</summary>
    private bool IsInOrder()
    {
        for (var i = 1; i < cells.Length; i++)
        {
            double above = cells[i - 1].Y + cells[i - 1].Height, below = cells[i].Y + cells[i].Height;
            if (above > below || above == below && cells[i - 1].X > cells[i].X) return false;
        }
        return true;
    }

    /// <summary>Fills areas. Neighbours of the same colour become one area, because viewers show thin lines where two only touch.</summary>
    private struct AreaFiller(PageCanvas page, double x, double y)
    {
        private (double X, double Y, double Width, double Height, RgbColor? Color)? _open;

        public void Add(double left, double top, double width, double height, RgbColor? color)
        {
            if (_open is { } last && last.Color == color && Same(last.Y, top) && Same(last.Height, height) && Same(last.X + last.Width, left))
            {
                _open = last with { Width = left + width - last.X };
                return;
            }
            Finish();
            _open = (left, top, width, height, color);
        }

        public void Finish()
        {
            if (_open is { Color: { } color } area) page.FillDecoration(x + area.X, y + area.Y, area.Width, area.Height, color);
            _open = null;
        }

        private static bool Same(double a, double b) => Math.Abs(a - b) < Space.Tolerance;
    }
}
