using System.Globalization;
using Folikon.Core.Documents;

namespace Folikon.Layout.Columns;

/// <summary>
/// A table on as many pages as it needs. Its header is repeated on each page, rows are only divided if
/// they are taller than a page, and totals stay with the last row.
/// </summary>
internal sealed class TableBlock : Block
{
    private readonly Shared _shared;
    private readonly int _next;
    private readonly RowGroup? _started;
    private readonly bool _isContinued;

    public TableBlock(IReadOnlyList<ColumnWidth> columns, IReadOnlyList<TableRow> header, IRowSource body, IReadOnlyList<TableRow> footer, TableStyle style)
        : this(new Shared(columns, header, body, footer, style), 0, null, isContinued: false) { }

    /// <param name="shared">The table.</param>
    /// <param name="next">The next row to place, if none is started.</param>
    /// <param name="started">The rest of rows that began on the page before.</param>
    /// <param name="isContinued">True if this is not the first page of the table.</param>
    private TableBlock(Shared shared, int next, RowGroup? started, bool isContinued) => (_shared, _next, _started, _isContinued) = (shared, next, started, isContinued);

    public override string Description => _shared.Description;

    public override WidthNeeds MeasureWidth(LayoutContext context) => ColumnWidths.Total(_shared.Columns, _shared.NeedsFor(context));

    public override Placement Place(Space space, LayoutContext context)
    {
        var widths = _shared.WidthsFor(space.Width, context);
        var (header, footer) = (_shared.Header?.LayOut(widths, _shared.Style.CellPadding, context), _shared.Footer?.LayOut(widths, _shared.Style.CellPadding, context));
        var parts = new List<PlacedRows>();
        var y = 0.0;
        if (header is not null)
        {
            if (!space.HasRoomFor(header.Height)) return space.IsFresh ? throw TooHigh("header", header.Height, space) : new(null, this);
            parts.Add(new(header, _shared.Header!, y, Section.Header));
            y = header.Height;
        }

        var (next, group, hasRows) = (_next, _started, false);
        while (group is not null || next < _shared.Body.Count)
        {
            group ??= _shared.ReadRows(next);
            var rows = group.LayOut(widths, _shared.Style.CellPadding, context, space.Height - y);
            var isLast = group.EndRow == _shared.Body.Count;
            if (space.HasRoomFor(y + rows.Height + (isLast ? footer?.Height ?? 0 : 0)))
            {
                Add(rows, isLast: true);
                (next, group) = (group.EndRow, null);
                continue;
            }

            if (!IsStillFresh()) return hasRows ? Continue(next, group) : new(null, this);
            // Even a page of their own is not enough for these rows, or only the totals do not fit below them.
            if (space.HasRoomFor(y + rows.Height))
            {
                Add(rows, isLast: true);
                return Continue(group.EndRow, null);
            }
            var (part, rest) = group.Divide(rows, space.Height - y, widths, _shared.Style.CellPadding, context);
            Add(part, isLast: false);
            if (part.Height > 0) return Continue(next, rest);
            group = rest;
            continue;

            void Add(LaidOutRows laidOut, bool isLast)
            {
                parts.Add(new(laidOut, group!, y, Section.Body, isLast));
                y += laidOut.Height;
                hasRows = true;
            }
        }

        if (footer is not null)
        {
            if (!space.HasRoomFor(y + footer.Height))
            {
                if (hasRows && !IsStillFresh()) return Continue(next, null);
                return space.IsFresh ? throw TooHigh("header together with the totals", y + footer.Height, space) : new(null, this);
            }
            parts.Add(new(footer, _shared.Footer!, y, Section.Footer));
            y += footer.Height;
        }
        return new(new Table(_shared, parts, y, _isContinued), null);

        // Rows without any height leave the page as it was.
        bool IsStillFresh() => space.IsFresh && y <= (header?.Height ?? 0);

        Placement Continue(int nextRow, RowGroup? rest) => new(new Table(_shared, parts, y, _isContinued), new TableBlock(_shared, nextRow, rest, isContinued: true) { SpaceAfter = SpaceAfter });
    }

    public override void AddStructure(StructureElement parent) => _shared.AddStructure(parent);

    private DocumentException TooHigh(string part, double height, Space space) => new(string.Create(CultureInfo.InvariantCulture,
        $"There is no room for {Description}. Its {part} needs {height:0.#} points of height, but the page has only {space.Height:0.#} points. Use smaller text, or make more room on the page."));

    private enum Section { Header, Body, Footer }

    /// <param name="IsLast">True if no later page has more of these rows.</param>
    private readonly record struct PlacedRows(LaidOutRows Rows, RowGroup Group, double Y, Section Section, bool IsLast = false);

    /// <summary>What the parts of a table on several pages have in common.</summary>
    private sealed class Shared
    {
        private WidthNeeds[]? _needs;
        private (double Available, double[] Widths)? _widths;

        // Set if a cell shows the page number. The widths are then only right for one page.
        private (int PageNumber, int? PageCount)? _measuredFor;
        private Dictionary<int, RowGroup>? _groups;
        private readonly Dictionary<Section, StructureElement> _elements = [];

        public Shared(IReadOnlyList<ColumnWidth> columns, IReadOnlyList<TableRow> header, IRowSource body, IReadOnlyList<TableRow> footer, TableStyle style)
        {
            (Columns, Body, Style) = (columns, body, style);
            Header = header.Count == 0 ? null : RowGroup.Read(new RowList(header), 0, columns.Count, takesAll: true, "Header row");
            Footer = footer.Count == 0 ? null : RowGroup.Read(new RowList(footer), 0, columns.Count, takesAll: true, "Total row");
            var first = header.Count > 0 ? header[0] : body.Count > 0 ? body[0] : null;
            Description = first is { Cells: [var cell, ..] } ? $"the table that starts with {cell.Content.Description}" : "the table";
        }

        public IReadOnlyList<ColumnWidth> Columns { get; }
        public RowGroup? Header { get; }
        public IRowSource Body { get; }
        public RowGroup? Footer { get; }
        public TableStyle Style { get; }
        public string Description { get; }

        public RowGroup ReadRows(int first) => _groups?[first] ?? RowGroup.Read(Body, first, Columns.Count, takesAll: false, "Row");

        public WidthNeeds[] NeedsFor(LayoutContext context)
        {
            if (_measuredFor is { } page && page != (context.PageNumber, context.PageCount)) (_needs, _widths) = (null, null);
            if (_needs is not null) return _needs;
            var pageUses = context.PageUses;
            var needs = new WidthNeeds[Columns.Count];
            var spanning = new Dictionary<(int Column, int Span), WidthNeeds>();
            Header?.Measure(needs, spanning, Style.CellPadding, context);
            for (var row = 0; row < Body.Count;)
            {
                context.Cancellation.ThrowIfCancellationRequested();
                var group = ReadRows(row);
                group.Measure(needs, spanning, Style.CellPadding, context);
                row = group.EndRow;
            }
            Footer?.Measure(needs, spanning, Style.CellPadding, context);

            foreach (var ((column, span), need) in spanning.OrderBy(s => s.Key.Span).ThenBy(s => s.Key.Column))
            {
                var covered = Enumerable.Range(column, span).ToList();
                var flexible = covered.Where(c => Columns[c] is not ColumnWidth.Fixed).ToList();
                if (flexible.Count == 0) continue;
                var missing = new WidthNeeds(Missing(n => n.Least), Missing(n => n.Comfortable), Missing(n => n.Full));
                foreach (var c in flexible) needs[c] = new(needs[c].Least + missing.Least, needs[c].Comfortable + missing.Comfortable, needs[c].Full + missing.Full);

                double Missing(Func<WidthNeeds, double> which) =>
                    Math.Max(0, which(need) - covered.Sum(c => Columns[c] is ColumnWidth.Fixed f ? f.Points : which(needs[c]))) / flexible.Count;
            }
            _measuredFor = context.PageUses == pageUses ? null : (context.PageNumber, context.PageCount);
            return _needs = needs;
        }

        public double[] WidthsFor(double available, LayoutContext context)
        {
            var needs = NeedsFor(context);
            if (_widths is { } known && known.Available == available) return known.Widths;
            var widths = ColumnWidths.Solve(Columns, needs, available, Description);
            _widths = (available, widths);
            return widths;
        }

        public void AddStructure(StructureElement parent)
        {
            if (Header is { HasHeader: false } || Header is null && Body.Count > 0 && !ReadRows(0).HasHeader) throw NotReadable(null);
            var table = parent.AddChild(StructureType.Table);
            if (Header is null && Body is RowList)
            {
                // Checkers warn about a body without a head, so all rows are directly in the table.
                _elements[Section.Body] = _elements[Section.Footer] = table;
                AddAllRows();
                Footer?.AddStructure(table);
                return;
            }
            if (Header is not null) Header.AddStructure(_elements[Section.Header] = table.AddChild(StructureType.TableHead));
            _elements[Section.Body] = table.AddChild(StructureType.TableBody);
            // Rows that already exist can contain headings, whose order has to be right from the start.
            if (Body is RowList) AddAllRows();
            if (Footer is not null) Footer.AddStructure(_elements[Section.Footer] = table.AddChild(StructureType.TableFoot));
        }

        private void AddAllRows()
        {
            var groups = new Dictionary<int, RowGroup>();
            for (var row = 0; row < Body.Count; row = groups[row].EndRow)
            {
                groups[row] = ReadRows(row);
                AddStructure(groups[row]);
            }
            _groups = groups;
        }

        /// <summary>Rows that are made on demand get their structure when they are drawn, because they do not exist before.</summary>
        public void AddStructure(RowGroup rows)
        {
            if (!_elements.TryGetValue(Section.Body, out var body)) return;
            if (Header is null && !rows.HasHeader) throw NotReadable(rows.FirstRow + 1);
            rows.AddStructure(body);
        }

        /// <summary>Rows that already existed can contain headings and pictures, which are checked at the end.</summary>
        public void CloseStructure(RowGroup rows)
        {
            if (_groups is null) rows.CloseStructure();
        }

        private static DocumentException NotReadable(int? row) => new($"The table has no header{(row is null ? "" : $" in row {row}")}, so screen readers cannot say what its cells mean. Give it a header row, or make the first cell of each row a header.");
    }

    private sealed class Table(Shared table, List<PlacedRows> parts, double height, bool isContinued) : Fragment
    {
        public override double Height => height;

        public override double? FirstBaseline => parts.Count > 0 ? parts[0].Rows.FirstBaseline : null;

        public override IEnumerable<Fragment> Parts => parts.Where(p => !(isContinued && p.Section == Section.Header)).SelectMany(p => p.Rows.Contents);

        public override void Draw(PageCanvas page, double x, double y)
        {
            var style = table.Style;
            Func<int, RgbColor?> background = r => r % 2 == 1 ? style.AlternateBackground : null;
            for (var i = 0; i < parts.Count; i++)
            {
                var (rows, group, top, section, isLast) = parts[i];
                switch (section)
                {
                    case Section.Header:
                        page.IsRepeated = isContinued;
                        rows.Draw(page, x, y + top, _ => style.HeaderBackground, style.HeaderLine, style.HeaderLineColor);
                        page.IsRepeated = false;
                        break;
                    case Section.Body:
                        table.AddStructure(group);
                        // Totals have their own line above them.
                        var isBeforeTotals = i + 1 < parts.Count && parts[i + 1].Section == Section.Footer;
                        rows.Draw(page, x, y + top, background, isBeforeTotals ? 0 : style.RowLine, style.RowLineColor);
                        if (isLast) table.CloseStructure(group);
                        break;
                    default:
                        if (style.HeaderLine > 0) page.FillDecoration(x, y + top, rows.Width, style.HeaderLine, style.HeaderLineColor);
                        rows.Draw(page, x, y + top, _ => null, 0, style.RowLineColor);
                        break;
                }
            }
        }
    }
}
