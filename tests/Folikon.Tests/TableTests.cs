using Folikon.Core.Tests;
using static Folikon.Tests.DocumentTests;

namespace Folikon.Tests;

public class TableTests
{
    private sealed record Item(string? Name, int Number, decimal? Amount, double Share, DateOnly? Date);

    private static readonly Item[] Items = [new("Bolt", 10234, 1234.5m, 0.19, new(2027, 1, 5)), new(null, 7, null, 0.055, null), new("Nut", -1, -0.5m, 1, new(2027, 12, 31))];

    [Fact]
    public void Formats_columns_by_kind()
    {
        using var pdf = Create(doc => doc.Table(Items, t =>
        {
            t.Column("Name", x => x.Name);
            t.Column("No", x => x.Number);
            t.Column("Count", x => x.Number).AsNumber(1);
            t.Column("Amount", x => x.Amount).AsMoney("EUR");
            t.Column("Plain", x => x.Amount);
            t.Column("Share", x => x.Share).AsPercent(1);
            t.Column("Date", x => x.Date).AsDate();
            t.Total("Sum", 1234m, null, 1.0, null);
        }));

        Assert.Equal(["Name No Count Amount Plain Share Date", "Bolt 10234 10.234,0 1.234,50\u00A0€ 1234,5 19,0\u00A0% 05.01.2027", "7 7,0 5,5\u00A0%",
            "Nut -1 -1,0 -0,50\u00A0€ -0,5 100,0\u00A0% 31.12.2027", "Sum 1.234,00\u00A0€ 100,0\u00A0%"], Rows(pdf));
        // Numbers end below each other, texts start below each other.
        var letters = pdf.Pdf.GetPage(1).Letters;
        Assert.Equal(3, letters.Where(l => l.Value == "€").Select(l => Math.Round(l.EndBaseLine.X, 1)).Count(x => x == Math.Round(letters.First(l => l.Value == "€").EndBaseLine.X, 1)));
        Assert.Equal(letters.First(l => l.Value == "B").StartBaseLine.X, letters.Last(l => l.Value == "N").StartBaseLine.X, 1);
    }

    [Fact]
    public void Says_which_cell_has_the_wrong_kind_of_value()
    {
        var message = Assert.Throws<DocumentException>(() => Create(doc => doc.Table(Items, t => t.Column("Artikel", x => x.Name).AsMoney("EUR")))).Message;
        Assert.All(["'Artikel'", "row 1", "'Bolt'"], part => Assert.Contains(part, message));

        Assert.Contains("'Tag'", Assert.Throws<DocumentException>(() => Create(doc => doc.Table(Items, t => t.Column("Tag", x => x.Number).AsDate()))).Message);
        Assert.Contains("column", Assert.Throws<DocumentException>(() => Create(doc => doc.Table(Items, _ => { }))).Message);
        Assert.Contains("'Sum'", Assert.Throws<DocumentException>(() => Create(doc => doc.Table(Items, t => { t.Column("A", x => x.Name); t.Total("Sum", 1); }))).Message);
        Assert.Contains("NaN", Assert.Throws<DocumentException>(() => Create(doc => doc.Table([double.NaN], t => t.Column("A", x => x).AsNumber(2)))).Message);
    }

    [Fact]
    public void Reads_the_rows_once()
    {
        var reads = 0;
        IEnumerable<int> Once()
        {
            if (++reads > 1) throw new InvalidOperationException("Databases do not like this.");
            for (var i = 0; i < 100; i++) yield return i;
        }

        var document = Pdf.Create(doc =>
        {
            Start(doc).Footer(f => f.PageNumbers("{0}/{1}"));
            doc.Table(Once(), t => t.Column("Number", x => x));
        });
        document.ToArray();
        document.ToArray();
        Assert.Equal(1, reads);
    }

    [Fact]
    public void A_table_without_rows_shows_its_header()
    {
        using var pdf = Create(doc => doc.Table(Array.Empty<int>(), t => { t.Column("Number", x => x); t.Column("Again", x => x); t.Subtotal("Net", 0); t.Total("Sum", 0); }));
        Assert.Equal(["Number Again", "Net 0", "Sum 0"], Rows(pdf));
    }

    [Fact]
    public void Text_columns_take_the_room_that_numbers_leave()
    {
        using var pdf = Create(doc => doc.Table(Items, t => { t.Column("Name", x => x.Name); t.Column("Amount", x => x.Amount).AsMoney("EUR"); t.Column("Fixed", x => x.Number).Width(100); }));
        var letters = pdf.Pdf.GetPage(1).Letters;
        // The last column starts 100 points before the margin, and the amounts end right before it.
        Assert.Equal(595.28 - 56.69 - 100 + 6, letters.First(l => l.Value == "F").StartBaseLine.X, 1);
        Assert.Equal(595.28 - 56.69 - 100 - 6, letters.First(l => l.Value == "€").EndBaseLine.X, 1);
    }

    [Fact]
    public void Free_tables_can_span_cells_and_contain_anything()
    {
        using var pdf = Create(doc => doc.Table(t =>
        {
            t.Columns(ColumnSize.Fixed(4.Cm), ColumnSize.Share(1), ColumnSize.Content);
            t.HeaderRow(r => { r.Cell("Group"); r.Cell("Details").Span(columns: 2); });
            t.Row(r => { r.Cell("A").Span(rows: 2).RowHeader(); r.Cell(c => { c.Paragraph("one"); c.Paragraph("two"); }).Background(new(250, 250, 250)); r.Cell("x").AlignRight().AlignBottom(); });
            t.Row(r => { r.Cell("three").AlignMiddle(); r.Cell("y").Bold(); });
            t.TotalRow(r => { r.Cell("Total").Span(columns: 2); r.Cell("3"); });
        }));

        Assert.Equal("GroupDetailsAonetwoxthreeyTotal3", pdf.Pdf.GetPage(1).Text);
        var table = Children(pdf, "StructTreeRoot/K")[0];
        Assert.Equal(["TH", "TD", "TD"], Enumerable.Range(0, 3).Select(i => pdf.Name(table, $"K/1/K/0/K/{i}/S")));
        Assert.Equal("Row", pdf.Name(table, "K/1/K/0/K/0/A/Scope"));
        Assert.Equal(2, pdf.Number(table, "K/0/K/0/K/1/A/ColSpan"));
        Assert.Equal("Row", pdf.Name(table, "K/2/K/0/K/0/A/Scope"));
    }

    /// <summary>The words of each line, from left to right.</summary>
    private static List<string> Rows(PdfInspector pdf) => [.. pdf.Pdf.GetPage(1).Letters.Where(l => l.Value != " ").GroupBy(l => Math.Round(l.StartBaseLine.Y, 1)).OrderByDescending(g => g.Key)
        .Select(g => string.Concat(g.OrderBy(l => l.StartBaseLine.X).Aggregate((Text: "", End: double.MinValue), (line, l) => (line.Text + (line.Text.Length > 0 && l.StartBaseLine.X - line.End > 1 ? " " : "") + l.Value, l.EndBaseLine.X)).Text))];

}
