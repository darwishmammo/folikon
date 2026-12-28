using Folikon.Core.Tests;
using UglyToad.PdfPig.Tokens;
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
    public void Nothing_is_rounded_unless_that_was_asked_for()
    {
        using var pdf = Create(doc => doc.Table(new (decimal Hours, decimal Rate, decimal Price)[] { (2.5m, 0.055m, 0.0235m), (10m, 0.2m, 1m) }, t =>
        {
            t.Column("Hours", x => x.Hours).AsNumber();
            t.Column("Rate", x => x.Rate).AsPercent();
            t.Column("Price", x => x.Price).AsMoney("EUR", decimals: 4);
        }));
        Assert.Equal(["Hours Rate Price", "2,5 5,5\u00A0% 0,0235\u00A0€", "10 20\u00A0% 1,0000\u00A0€"], Rows(pdf));
    }

    /// <summary>However crowded a table is, each number must be on one line or the table must be refused.</summary>
    [Fact]
    public void Numbers_and_dates_are_never_divided_however_they_got_into_the_table()
    {
        string[] numbers = ["1023456789", "12345,75", "05.01.2027", "1.234.567,50\u00A0€"];
        var (created, refused) = (0, 0);
        for (var width = 100; width <= 500; width += 10)
        {
            foreach (var isFree in new[] { true, false })
            {
                try
                {
                    using var pdf = Create(doc =>
                    {
                        doc.Page(new(width, 400)).Margins(10);
                        if (isFree)
                        {
                            doc.Table(t =>
                            {
                                t.HeaderRow(r => { r.Cell("Unterlegscheiben"); r.Cell("A"); r.Cell("B"); r.Cell("C"); r.Cell("D"); });
                                t.Row(r => { r.Cell("Donaudampfschifffahrt und mehr"); foreach (var number in numbers) r.Cell(number); });
                            });
                        }
                        else
                        {
                            doc.Table([1023456789], t =>
                            {
                                t.Column("Unterlegscheiben", _ => "Donaudampfschifffahrt und mehr");
                                t.Column("A", x => x);
                                t.Column("B", _ => 12345.75m);
                                t.Column("C", _ => new DateOnly(2027, 1, 5));
                                t.Column("D", _ => doc.Format.Money(1234567.5m, "EUR"));
                            });
                        }
                    });
                    created++;
                    var lines = pdf.Pdf.GetPage(1).Letters.GroupBy(l => Math.Round(l.StartBaseLine.Y, 1)).Select(g => string.Concat(g.OrderBy(l => l.StartBaseLine.X).Select(l => l.Value))).ToList();
                    Assert.All(numbers, number => Assert.True(lines.Exists(l => l.Contains(number, StringComparison.Ordinal)), $"{number} is divided at {width}: {string.Join(" | ", lines)}"));
                }
                catch (DocumentException) { refused++; }
            }
        }
        Assert.True(created > 30 && refused > 5, $"{created} created, {refused} refused.");
    }

    /// <summary>A row without content in the little room below a high header once gave endless pages.</summary>
    [Fact]
    public void Very_little_room_below_the_header_never_gives_endless_pages()
    {
        for (var height = 100; height <= 220; height++)
        {
            var document = Pdf.Create(doc => Start(doc).Page(new(300, height)).Margins(20).Table(t =>
            {
                t.HeaderRow(r => r.Cell("1\n2\n3\n4\n5\n6\n7"));
                t.Row(r => r.Cell((string?)null));
                t.Row(r => r.Cell((string?)null));
            }));
            try { document.Save(new LimitedStream()); }
            catch (DocumentException) { }
        }
    }

    [Fact]
    public void Headings_can_be_in_table_cells()
    {
        using var pdf = Create(doc =>
        {
            doc.Heading("One");
            doc.Heading("Two", 2);
            doc.Table(t => { t.HeaderRow(r => r.Cell("Header")); t.Row(r => r.Cell(c => c.Heading("Three", 3))); });
            doc.Heading("Four", 4);
            doc.Heading("Next");
        });
        Assert.Equal("OneTwoHeaderThreeFourNext", pdf.Pdf.GetPage(1).Text);

        // A level that is really skipped is still refused before anything is written.
        var stream = new MemoryStream();
        var wrong = Pdf.Create(doc => { Start(doc).Heading("One"); doc.Table(t => { t.HeaderRow(r => r.Cell("Header")); t.Row(r => r.Cell("Text")); }); doc.PageBreak(); doc.Heading("Three", 3); });
        Assert.Throws<DocumentException>(() => wrong.Save(stream));
        Assert.Equal(0, stream.Length);
    }

    private sealed class LimitedStream : MemoryStream
    {
        private long _length;
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if ((_length += buffer.Length) > 1_000_000) throw new InvalidOperationException("Endless pages.");
        }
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

    private sealed class Address;

    [Fact]
    public void Values_without_a_format_are_refused()
    {
        var flag = Assert.Throws<DocumentException>(() => Create(doc => doc.Table([true], t => t.Column("Paid", x => x)))).Message;
        Assert.All(["'Paid'", "row 1", "Boolean", "text"], part => Assert.Contains(part, flag));
        var other = Assert.Throws<DocumentException>(() => Create(doc => doc.Table([1, 2], t => t.Column("Place", x => x == 1 ? null : new Address())))).Message;
        Assert.All(["'Place'", "row 2", "Address"], part => Assert.Contains(part, other));

        // These have a text that makes sense.
        using var pdf = Create(doc => doc.Table([1], t => { t.Column("Day", _ => DayOfWeek.Monday); t.Column("Letter", _ => 'x'); t.Column("Link", _ => new Uri("https://a.example/")); t.Column("Time", _ => new TimeOnly(9, 30)); }));
        Assert.Equal("Monday x https://a.example/ 09:30", Rows(pdf)[1]);
    }

    /// <summary>Not when the document is saved, far away from the mistake, and also if the table has no rows.</summary>
    [Fact]
    public void A_wrong_format_is_an_error_at_once() => Pdf.Create(doc => Start(doc).Table(Array.Empty<decimal>(), t =>
    {
        var column = t.Column("Amount", x => x);
        Assert.All(new Action[] { () => column.AsMoney("EUR", -1), () => column.AsNumber(29), () => column.AsPercent(-1) }, wrong => Assert.Equal("decimals", Assert.Throws<ArgumentOutOfRangeException>(wrong).ParamName));
        Assert.All(new Action[] { () => column.AsMoney("euro"), () => column.AsMoney("€", 2) }, wrong => Assert.Contains("ISO 4217", Assert.Throws<DocumentException>(wrong).Message));
    }));

    /// <summary>Without <c>Columns</c>, the first row says how many columns there are, and a table with a billion of them would fill the memory.</summary>
    [Theory, InlineData(0), InlineData(1001), InlineData(int.MaxValue)]
    public void A_cell_cannot_cover_any_number_of_columns(int columns) => Pdf.Create(doc => Start(doc).Table(t => t.Row(r =>
    {
        r.Cell("a").RowHeader();
        Assert.Contains("1 to 1000 columns", Assert.Throws<ArgumentOutOfRangeException>(() => r.Cell("b").Span(columns)).Message);
    })));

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

    /// <summary>PAC warns about a table body without a table head. PDF allows both, so there is no reason to keep it.</summary>
    [Fact]
    public void A_table_with_row_headers_only_has_its_rows_directly()
    {
        using var pdf = Create(doc => doc.Table(t =>
        {
            t.Row(r => { r.Cell("Net").RowHeader(); r.Cell("1"); });
            t.TotalRow(r => { r.Cell("Total"); r.Cell("2"); });
        }));
        Assert.Equal(["TR", "TR"], Children(pdf, "StructTreeRoot/K").Select(t => pdf.Get<ArrayToken>(t, "K").Data.Select(r => pdf.Name(r, "S"))).Single());
        Assert.Equal("Net1Total2", pdf.Pdf.GetPage(1).Text);
    }

    /// <summary>PDF/UA asks for the same number of columns in each row, and a row that is covered from above would have none.</summary>
    [Theory, InlineData("header"), InlineData("body"), InlineData("total")]
    public void A_row_without_cells_of_its_own_is_an_error(string place)
    {
        var message = Assert.Throws<DocumentException>(() => Create(doc => doc.Table(t =>
        {
            var add = place switch { "header" => t.HeaderRow, "body" => (Func<Action<FreeRowBuilder>, FreeRowBuilder>)t.Row, _ => t.TotalRow };
            if (place != "header") t.HeaderRow(r => { r.Cell("a"); r.Cell("b"); });
            add(r => { r.Cell("a").Span(rows: 2); r.Cell("b").Span(rows: 2); });
            add(r => { });
            if (place == "header") t.Row(r => { r.Cell("a"); r.Cell("b"); });
        }))).Message;
        Assert.Contains("no cells of its own", message);
    }

    /// <summary>Totals are always at the bottom. Moving the row there would show amounts in another order than the code.</summary>
    [Fact]
    public void A_row_after_a_total_is_an_error()
    {
        var message = Assert.Throws<DocumentException>(() => Create(doc => doc.Table(t => { t.HeaderRow(r => r.Cell("A")); t.SubtotalRow(r => r.Cell("Gross")); t.Row(r => r.Cell("Paid")); t.TotalRow(r => r.Cell("Due")); }))).Message;
        Assert.Contains("SubtotalRow", message);
    }

    [Fact]
    public void A_fitting_column_takes_no_spare_room()
    {
        using var pdf = Create(doc => doc.Table(t =>
        {
            t.Columns(ColumnSize.Fit, ColumnSize.Share(1), ColumnSize.Fit);
            t.HeaderRow(r => { r.Cell("No."); r.Cell("Text"); r.Cell("End").AlignRight(); });
            t.Row(r => { r.Cell("12"); r.Cell("a"); r.Cell("1").AlignRight(); });
        }));
        var letters = pdf.Pdf.GetPage(1).Letters;
        // Both cells have 6 points of padding on each side.
        Assert.Equal(letters.First(l => l.Value == ".").EndBaseLine.X + 12, letters.First(l => l.Value == "T").StartBaseLine.X, 0.5);
        Assert.Equal(595.28 - 56.69 - 6, letters.First(l => l.Value == "d").EndBaseLine.X, 1);
    }

    [Fact]
    public void Cells_and_columns_can_keep_their_text_on_one_line()
    {
        const string Reference = "B-2026 88/1";
        var words = string.Concat(Enumerable.Repeat("word ", 200));
        using var free = Create(doc => doc.Table(t => { t.HeaderRow(r => { r.Cell("Name"); r.Cell("Text"); }); t.Row(r => { r.Cell(Reference).NoWrap(); r.Cell(words); }); }));
        using var typed = Create(doc => doc.Table([1], t => { t.Column("Name", _ => Reference).NoWrap(); t.Column("Text", _ => words); }));
        Assert.All([free, typed], pdf => Assert.StartsWith(Reference + " word", Rows(pdf)[1]));
    }

    [Fact]
    public void Totals_can_be_changed()
    {
        using var pdf = Create(doc =>
        {
            doc.Table([1], t => { t.Column("A", _ => "a"); t.Column("B", x => x); t.Subtotal("Net", 1).Background(new(0, 255, 0)); t.Total("Sum", 2); });
            doc.Table(t => { t.HeaderRow(r => { r.Cell("C"); r.Cell("D"); }); t.Row(r => { r.Cell("c"); r.Cell("d"); }); t.SubtotalRow(r => { r.Cell("Pre"); r.Cell("3"); }); t.TotalRow(r => { r.Cell("End"); r.Cell("4"); }); });
        });
        var fonts = pdf.Pdf.GetPage(1).Letters.ToLookup(l => l.Value, l => l.FontName!.Contains("Bold", StringComparison.Ordinal));
        Assert.Equal((false, true), (fonts["N"].Single(), fonts["S"].Single()));
        Assert.Equal((false, true, false, true), (fonts["P"].Single(), fonts["E"].Single(), fonts["3"].Single(), fonts["4"].Single()));
        var second = Children(pdf, "StructTreeRoot/K")[1];
        Assert.Equal("Row", pdf.Name(second, "K/2/K/0/K/0/A/Scope"));
        Assert.Contains(pdf.Pdf.GetPage(1).Paths, p => p.FillColor?.ToRGBValues() is (0, 1, 0));
    }

    /// <summary>The words of each line, from left to right.</summary>
    private static List<string> Rows(PdfInspector pdf) => [.. pdf.Pdf.GetPage(1).Letters.Where(l => l.Value != " ").GroupBy(l => Math.Round(l.StartBaseLine.Y, 1)).OrderByDescending(g => g.Key)
        .Select(g => string.Concat(g.OrderBy(l => l.StartBaseLine.X).Aggregate((Text: "", End: double.MinValue), (line, l) => (line.Text + (line.Text.Length > 0 && l.StartBaseLine.X - line.End > 1 ? " " : "") + l.Value, l.EndBaseLine.X)).Text))];

}
