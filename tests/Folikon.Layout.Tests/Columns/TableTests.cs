using Folikon.Core.Documents;
using Folikon.Core.Tests;
using Folikon.Layout.Blocks;
using Folikon.Layout.Columns;
using Folikon.Layout.Text;
using UglyToad.PdfPig.Tokens;
using static Folikon.Layout.Tests.FakeBlock;

namespace Folikon.Layout.Tests.Columns;

public class TableTests
{
    private static readonly TableStyle Plain = new();
    private static readonly ColumnWidth Content = new ColumnWidth.Content();

    [Fact]
    public void The_header_repeats_on_every_page()
    {
        var table = Fake([Row(H("h", 10))], [.. Enumerable.Range(1, 5).Select(i => Row(C($"r{i}", 20)))]);

        Assert.Equal(["h@0+10 r1@10+20 r2@30+20", "h@0+10 r3@10+20 r4@30+20", "h@0+10 r5@10+20"], PagesOf(table, 50));
        Assert.Equal(["h@0+10"], PagesOf(Fake([Row(H("h", 10))], []), 50));
    }

    [Fact]
    public void A_repeated_header_is_read_once()
    {
        using var pdf = LayoutTest.Draw(Texts(["Item", "Price"], [.. Enumerable.Range(1, 100).Select(i => new[] { $"Row{i}", $"{i}" })]), 200, 300);

        Assert.InRange(pdf.Pdf.NumberOfPages, 4, 10);
        Assert.All(pdf.Pdf.GetPages(), p => Assert.StartsWith("ItemPrice", p.Text));
        var table = pdf.Get(pdf.Catalog, "StructTreeRoot/K/K/0");
        Assert.Equal(["THead", "TBody"], pdf.Get<ArrayToken>(table, "K").Data.Select(s => pdf.Name(s, "S")));
        Assert.Equal("TH", pdf.Name(Assert.Single(pdf.Get<ArrayToken>(table, "K/0/K").Data), "K/0/S"));
        Assert.Equal(100, pdf.Get<ArrayToken>(table, "K/1/K").Data.Count);
        Assert.DoesNotContain("/Artifact BMC\nBT", PdfInspector.Text(pdf.Get<StreamToken>(pdf.Catalog, "Pages/Kids/0/Contents")));
        Assert.Contains("/Artifact BMC\nBT", PdfInspector.Text(pdf.Get<StreamToken>(pdf.Catalog, "Pages/Kids/1/Contents")));
    }

    [Fact]
    public void Rows_stay_whole_unless_taller_than_a_page()
    {
        var before = new FakeBlock("x", 25);
        // The header needs room for the first row, too.
        Assert.Equal(["x@0+25", "h@0+10 r@10+20"], PagesOf(new StackBlock([before, Fake([Row(H("h", 10))], [Row(C("r", 20, step: 5))])]), 50));
        Assert.Equal(["h@0+10 r@10+40", "h@0+10 r@10+40", "h@0+10 r@10+20 s@30+5"], PagesOf(Fake([Row(H("h", 10))], [Row(C("r", 100, step: 10)), Row(C("s", 5))]), 50));
        Assert.Contains("header", Assert.Throws<DocumentException>(() => PagesOf(Fake([Row(H("h", 60))], [Row(C("r", 20))]), 50)).Message);
    }

    /// <summary>Otherwise the page before the tall row would be blank.</summary>
    [Fact]
    public void Rows_without_height_do_not_send_a_tall_row_to_the_next_page() =>
        Assert.Equal(["h@0+10 e@10+0 r@10+40", "h@0+10 r@10+40", "h@0+10 r@10+20"], PagesOf(Fake([Row(H("h", 10))], [Row(C("e", 0)), Row(C("r", 100, step: 10))]), 50));

    [Fact]
    public void Connected_rows_without_height_do_not_send_a_tall_row_to_the_next_page() =>
        Assert.Equal(["a@0+0 b@30,0+0 c@30,0+50", "c@30,0+50"], PagesOf(new TableBlock([new ColumnWidth.Fixed(30), new ColumnWidth.Fixed(30)], [],
            new RowList([Row(H("a", 0) with { RowSpan = 2 }, C("b", 0)), Row(C("c", 100, step: 10))]), [], Plain), 50));

    /// <summary>A long table in a cell was once laid out to its end for every page, so twice as many rows took four times as long.</summary>
    [Theory, InlineData(1), InlineData(2)]
    public void Long_content_in_a_cell_is_not_laid_out_again_for_every_page(int rowSpan)
    {
        const int rows = 400;
        var inner = Fake([Row(H("h", 10))], [.. Enumerable.Range(1, rows).Select(i => Row(C($"r{i}", 10)))]);
        List<TableRow> outer = [Row(new TableCell(inner, Header: HeaderScope.Row) { RowSpan = rowSpan }, C("a", 10))];
        if (rowSpan == 2) outer.Add(Row(C("b", 10)));
        var pages = new List<string>();

        var placements = CountPlacements(() => pages = PagesOf(new TableBlock([Content, Content], [], new RowList(outer), [], Plain), 110));

        // Rows that are connected are first divided between two of them, which takes another page.
        Assert.Equal(39 + rowSpan, pages.Count);
        Assert.Equal(Enumerable.Range(1, rows).Select(i => $"r{i}"), string.Join(" ", pages).Split(' ').Select(p => p.Split('@')[0]).Where(p => p[0] == 'r'));
        Assert.InRange(placements, rows, 4 * rows);
    }

    /// <summary>Space is cut off at the end of a page. A row that only fits because of that still moves to the next page first.</summary>
    [Fact]
    public void A_row_with_more_space_than_a_page_moves_to_the_next_one()
    {
        var tall = new StackBlock([new FakeBlock("a", 10), new SpacerBlock(1000), new FakeBlock("b", 10)]);

        Assert.Equal(["x@0+20", "a@0+10", "b@0+10"], PagesOf(new StackBlock([new FakeBlock("x", 20), new TableBlock([Content], [], new RowList([Row(new TableCell(tall, Header: HeaderScope.Row))]), [], Plain)]), 50));
    }

    [Fact]
    public void Totals_stay_with_the_last_row()
    {
        TableBlock Totals(double last) => Fake([Row(H("h", 10))], [Row(C("r", 20)), Row(C("s", last, step: 10))], [Row(C("t", 10))]);

        Assert.Equal(["h@0+10 r@10+20 s@30+20 t@50+10"], PagesOf(Totals(20), 60));
        Assert.Equal(["h@0+10 r@10+20", "h@0+10 s@10+20 t@30+10"], PagesOf(Totals(20), 59));
        // The last row fills the page, so the totals need another one.
        Assert.Equal(["h@0+10 r@10+20", "h@0+10 s@10+45", "h@0+10 t@10+10"], PagesOf(Totals(45), 59));
        Assert.Equal(["h@0+10 t@10+10"], PagesOf(Fake([Row(H("h", 10))], [], [Row(C("t", 10))]), 59));
    }

    [Fact]
    public void Cells_can_span_columns_and_rows()
    {
        ColumnWidth[] columns = [new ColumnWidth.Fixed(30), new ColumnWidth.Fixed(30), new ColumnWidth.Fixed(40)];
        TableRow[] rows = [Row(H("a", 50) with { RowSpan = 2 }, C("b", 20) with { ColumnSpan = 2 }), Row(C("c", 10), C("d", 10)), Row(H("e", 10), C("f", 10), C("g", 10))];

        // The second row is made taller so that the first cell fits.
        Assert.Equal(["a@0+50 b@30,0+20 c@30,20+10 d@60,20+10 e@50+10 f@30,50+10 g@60,50+10"], PagesOf(new TableBlock(columns, [], new RowList(rows), [], Plain), 100));
        // Rows that are connected move together.
        Assert.Equal(2, PagesOf(new StackBlock([new FakeBlock("x", 60), new TableBlock(columns, [], new RowList(rows), [], Plain)]), 100).Count);
        Assert.Equal("x@0+60", PagesOf(new StackBlock([new FakeBlock("x", 60), new TableBlock(columns, [], new RowList(rows), [], Plain)]), 100)[0]);
    }

    [Fact]
    public void Connected_rows_that_are_taller_than_a_page_are_divided_between_rows()
    {
        ColumnWidth[] columns = [new ColumnWidth.Fixed(30), new ColumnWidth.Fixed(30)];
        var table = new TableBlock(columns, [], new RowList([Row(H("a", 40, step: 20) with { RowSpan = 3 }, C("b", 30)), Row(C("c", 30)), Row(C("d", 30))]), [], Plain);

        Assert.Equal(["a@0+40 b@30,0+30 c@30,30+30", "d@30,0+30"], PagesOf(table, 70));
        Assert.Equal(["a@0+20 b@30,0+30", "a@0+20 c@30,0+30", "d@30,0+30"], PagesOf(table, 35));
    }

    [Fact]
    public void Columns_fit_their_content()
    {
        FakeBlock Wide(string name, double width) => new(name, 10, width: width);
        var table = new TableBlock([Content, Content], [], new RowList([Row(new(Wide("a", 50), Header: HeaderScope.Row), new(Wide("b", 50))), Row(new TableCell(Wide("c", 200), ColumnSpan: 2, Header: HeaderScope.Row))]), [], Plain);
        Assert.Equal(["a@0+10 b@100,0+10 c@10+10"], PagesOf(table, 100, width: 200));
        Assert.Equal(new WidthNeeds(40, 100, 200), table.MeasureWidth(LayoutTest.Context()));

        // Without a cell over both, the widths follow the content.
        table = new TableBlock([Content, Content], [Row(new TableCell(Wide("a", 30), Header: HeaderScope.Column), new TableCell(Wide("b", 90), Header: HeaderScope.Column))], new RowList([]), [], Plain with { CellPadding = new(1, 2, 3, 4) });
        Assert.Equal(["a@4,1+10 b@40,1+10"], PagesOf(table, 100, width: 132));
    }

    [Fact]
    public void Empty_cells_keep_their_place()
    {
        string?[][] rows = [["a", "b", "c"], [null, "", " "], ["d", null, "f"]];
        using var pdf = LayoutTest.Draw(Texts(["x", "y", "z"], rows), 300, 300);

        var body = pdf.Get<ArrayToken>(pdf.Catalog, "StructTreeRoot/K/K/0/K/1/K").Data;
        Assert.Equal([3, 3, 3], body.Select(r => pdf.Get<ArrayToken>(r, "K").Data.Count));
        var letters = pdf.Pdf.GetPage(1).Letters.ToDictionary(l => l.Value, l => l.StartBaseLine);
        Assert.Equal((letters["a"].X, letters["c"].X), (letters["d"].X, letters["f"].X));
    }

    [Fact]
    public void Amounts_are_never_broken()
    {
        TableBlock Table() => new([Content, Content], [Row(Text("Leistung", HeaderScope.Column), Text("Betrag", HeaderScope.Column))],
            new RowList([Row(Text("Unterlegscheiben und Schrauben in verschiedenen Größen"), new(LayoutTest.Paragraph("1.234.567,89\u00A0€", wrapping: Wrapping.BetweenWords)))]), [], Plain);

        // Even where the text column has to break its words.
        for (var width = 90; width < 300; width += 10)
            Assert.Contains(Lines(LayoutTest.Draw(Table(), width, 500)), l => l.Contains("1.234.567,89\u00A0€", StringComparison.Ordinal));

        var message = Assert.Throws<DocumentException>(() => LayoutTest.Draw(Table(), 60, 500)).Message;
        Assert.Contains("table", message);
        Assert.Contains("60 points", message);

        static List<string> Lines(PdfInspector pdf)
        {
            using (pdf) return LayoutTest.LinesOf(pdf);
        }
    }

    [Fact]
    public void Refuses_a_table_that_cannot_be_read_aloud()
    {
        var noHeader = new TableBlock([Content], [], new RowList([Row(C("a", 10))]), [], Plain);
        Assert.Contains("header", Assert.Throws<DocumentException>(() => LayoutTest.Draw(noHeader, 100, 100)).Message);
        Assert.Contains("header", Assert.Throws<DocumentException>(() => LayoutTest.Draw(Fake([Row(C("h", 10))], [Row(C("a", 10))]), 100, 100)).Message);
        Assert.Contains("row 2", Assert.Throws<DocumentException>(() =>
            LayoutTest.Draw(new TableBlock([Content], [], new RowList([Row(H("a", 10)), Row(C("b", 10))]), [], Plain), 100, 100)).Message);
    }

    [Fact]
    public void Refuses_rows_that_do_not_match_the_columns()
    {
        ColumnWidth[] two = [Content, Content];
        AssertRefused("Row 2", "1 of 2", Row(H("a", 1), C("b", 1)), Row(C("c", 1)));
        AssertRefused("Row 1", "3 of 2", Row(H("a", 1), C("b", 1) with { ColumnSpan = 2 }));
        AssertRefused("Row 2", "3 of 2", Row(H("a", 1) with { RowSpan = 2 }, C("b", 1)), Row(C("c", 1), C("d", 1)));
        AssertRefused("Row 1", "2 rows below", Row(H("a", 1) with { RowSpan = 3 }, C("b", 1)));

        void AssertRefused(string row, string problem, params TableRow[] rows)
        {
            var message = Assert.Throws<DocumentException>(() => PagesOf(new TableBlock(two, [], new RowList(rows), [], Plain), 100)).Message;
            Assert.Contains(row, message);
            Assert.Contains(problem, message);
        }
    }

    [Fact]
    public void Lines_and_backgrounds_have_no_gaps()
    {
        var style = new TableStyle { HeaderBackground = new(200, 200, 200), HeaderLine = 1, RowLine = 0.5, AlternateBackground = new(240, 240, 240) };
        TableRow[] rows = [Row(C("a", 10), C("b", 10)), Row(C("c", 10), C("d", 10) with { Background = new(9, 9, 9) })];
        using var pdf = LayoutTest.Draw(new TableBlock([new ColumnWidth.Fixed(50), new ColumnWidth.Fixed(50)],
            [Row(new TableCell(LayoutTest.Paragraph("x"), Header: HeaderScope.Column), new TableCell(LayoutTest.Paragraph("y"), Header: HeaderScope.Column))],
            new RowList([.. rows.Select(r => new TableRow([.. r.Cells.Select((c, i) => c with { Content = LayoutTest.Paragraph($"{i}") })]))]), [], style), 100, 100);

        var areas = PdfInspector.Text(pdf.Get<StreamToken>(pdf.Catalog, "Pages/Kids/0/Contents")).Split('\n').Where(l => l.EndsWith(" re", StringComparison.Ordinal));
        // One area for each row, not for each cell: viewers show thin lines between areas that only touch.
        Assert.Equal(["0 86 100 14 re", "0 86 100 1 re", "0 72 100 0.5 re", "0 58 50 14 re", "50 58 50 14 re", "0 58 100 0.5 re"], areas);
    }

    /// <summary>Review focus: the row is one element, however many pages it needs, and it is complete before the next one begins.</summary>
    [Fact]
    public void Rows_over_three_pages_stay_one_row()
    {
        var tall = string.Join("\n", Enumerable.Range(0, 35).Select(i => $"Zeile {i}"));
        // Rows that are made on demand, as for lists of data.
        var rows = new Made(12, i => new([new(LayoutTest.Paragraph($"{i}"), Header: HeaderScope.Row), new(LayoutTest.Paragraph(i == 1 ? tall : $"Text {i}")), new(LayoutTest.Paragraph($"Ende {i}"))]));
        var table = new TableBlock([new ColumnWidth.Share(1), new ColumnWidth.Share(1), new ColumnWidth.Share(1)], [], rows, [], new TableStyle());
        var stream = new MemoryStream();
        new Folikon.Layout.Pages.DocumentLayout(table, new Folikon.Layout.Pages.PageTemplate(300, 200, new(20), null, null, null, 10), LayoutTest.Context()).Write(new DocumentWriter(stream, Folikon.Tests.Shared.SampleDocuments.Properties("Table", "de-DE")));

        using var pdf = new PdfInspector(stream.ToArray());
        Assert.InRange(pdf.Pdf.NumberOfPages, 4, 6);
        var found = Tag.Read(pdf).OfType("TR").Select(r => r.Children.Select(c => c.AllText.Trim()).ToList()).ToList();
        Assert.Equal(12, found.Count);
        for (var i = 0; i < 12; i++) Assert.Equal([$"{i}", i == 1 ? tall.Replace('\n', ' ') : $"Text {i}", $"Ende {i}"], found[i]);
    }

    private sealed class Made(int count, Func<int, TableRow> row) : IRowSource
    {
        public int Count => count;
        public TableRow this[int index] => row(index);
    }

    [Fact]
    public void Long_tables_do_not_keep_their_rows()
    {
        var rows = new CountedRows(20_000);
        var block = new TableBlock([Content, Content], [Row(Text("Item", HeaderScope.Column), Text("Price", HeaderScope.Column))], rows, [], Plain);
        var document = new DocumentWriter(Stream.Null, Folikon.Tests.Shared.SampleDocuments.Properties("Long", "en"));
        block.AddStructure(document.Root);
        var context = LayoutTest.Context();
        var mostAlive = 0;
        for (Block? rest = block; rest is not null;)
        {
            var placement = rest.Place(new(500, 800, true), context);
            placement.Part!.Draw(document.BeginPage(500, 800), 0, 0);
            document.Flush();
            rest = placement.Rest;
            if (document.PageCount % 50 == 0) mostAlive = Math.Max(mostAlive, rows.CountAlive());
        }
        document.Finish();
        Assert.InRange(mostAlive, 1, 500);
    }

    private sealed class CountedRows(int count) : IRowSource
    {
        private readonly List<WeakReference> _made = [];
        public int Count => count;

        public TableRow this[int index]
        {
            get
            {
                var row = Row(Text($"Row {index}"), Text($"{index % 100}"));
                _made.Add(new(row.Cells[0]));
                return row;
            }
        }

        public int CountAlive()
        {
            GC.Collect();
            return _made.Count(r => r.IsAlive);
        }
    }

    private static TableRow Row(params TableCell[] cells) => new(cells);
    private static TableCell H(string name, double height, double? step = null) => new(new FakeBlock(name, height, step), Header: HeaderScope.Column);
    private static TableCell C(string name, double height, double? step = null) => new(new FakeBlock(name, height, step));
    private static TableCell Text(string? text, HeaderScope? header = null) => new(LayoutTest.Paragraph(text), Header: header);
    private static TableBlock Fake(TableRow[] header, TableRow[] body, TableRow[]? footer = null) => new([Content], header, new RowList(body), footer ?? [], Plain);

    private static TableBlock Texts(string[] header, string?[][] rows) => new([.. header.Select(_ => Content)],
        [Row([.. header.Select(h => Text(h, HeaderScope.Column))])], new RowList([.. rows.Select(r => Row([.. r.Select(t => Text(t))]))]), [], Plain);
}
