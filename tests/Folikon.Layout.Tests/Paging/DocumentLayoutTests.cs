using System.Globalization;
using Folikon.Core.Documents;
using Folikon.Core.Tests;
using Folikon.Layout.Blocks;
using Folikon.Layout.Columns;
using Folikon.Layout.Pages;
using Folikon.Layout.Text;
using Folikon.Tests.Shared;
using UglyToad.PdfPig.Tokens;
using static Folikon.Layout.Tests.LayoutTest;

namespace Folikon.Layout.Tests.Paging;

public class DocumentLayoutTests
{
    private static readonly PageTemplate Page = new(300, 200, new(20), Header: null, FirstHeader: null, Footer: null, Gap: 10);

    private static ParagraphBlock PageNumbers(string between = " von ") =>
        new([new TextInline("Seite ", Style), new PageNumberInline(Style), new TextInline(between, Style), new PageCountInline(Style)], HorizontalAlignment.Left);

    [Fact]
    public void Page_numbers_know_the_total()
    {
        using var pdf = Write(Lines(100), Page with { Footer = PageNumbers() });

        // 200 minus margins, footer and gap leave 136 points, which are 9 lines.
        Assert.Equal(12, pdf.Pdf.NumberOfPages);
        for (var page = 1; page <= 12; page++)
        {
            Assert.EndsWith($"Seite {page} von 12", pdf.Pdf.GetPage(page).Text);
            var content = PdfInspector.Text(pdf.Get<StreamToken>(pdf.Catalog, $"Pages/Kids/{page - 1}/Contents"));
            Assert.Contains("/Subtype/Footer", content);
        }
        Assert.Equal(100, pdf.Get<ArrayToken>(pdf.Catalog, "StructTreeRoot/K/K").Data.Count);
        Assert.Equal(20 + Style.Extent().Below, pdf.Pdf.GetPage(1).Letters[^1].StartBaseLine.Y, 2);
    }

    /// <summary>Laying out everything twice, only to know the total, would cost a fifth of the time.</summary>
    [Fact]
    public void Page_totals_do_not_need_a_second_layout()
    {
        var placed = 0;
        var blocks = Enumerable.Range(0, 1000).Select(i => new CountingBlock(() => placed++)).ToList();
        using var pdf = Write(new StackBlock(blocks), Page with { Footer = PageNumbers() });
        Assert.EndsWith($"Seite 1 von {pdf.Pdf.NumberOfPages}", pdf.Pdf.GetPage(1).Text);
        // A block that does not fit is tried again on the next page.
        Assert.InRange(placed, 1000, 1000 + pdf.Pdf.NumberOfPages);
    }

    private sealed class CountingBlock(Action placed) : Block
    {
        public override string Description => "a block that counts";

        public override WidthNeeds MeasureWidth(LayoutContext context) => default;

        public override Placement Place(Space space, LayoutContext context)
        {
            placed();
            return space.HasRoomFor(20) ? new(new EmptyFragment(20), null) : new(null, this);
        }

        public override void AddStructure(StructureElement parent) { }
    }

    [Theory, InlineData(9), InlineData(10), InlineData(99), InlineData(100), InlineData(1000)]
    public void Page_totals_are_right_in_every_place(int pages)
    {
        ParagraphBlock Numbers(HorizontalAlignment alignment) => new([new TextInline("Seite ", Style), new PageNumberInline(Style), new TextInline(" von ", Style), new PageCountInline(Style)], alignment);
        foreach (var alignment in Enum.GetValues<HorizontalAlignment>())
        {
            var header = new StackBlock([Paragraph("Bericht"), Numbers(alignment)]);
            var (first, other) = (Page with { Header = header, Footer = Numbers(alignment), FirstHeader = Paragraph("Titel") }, Page with { Width = 400, Footer = Numbers(alignment) });
            var body = new StackBlock([.. Enumerable.Range(0, pages - 1).SelectMany(i => new Block[] { Paragraph($"{i}"), new PageBreakBlock() })]);
            using var pdf = Write([new(body, first), new(Paragraph("Ende"), other)]);

            Assert.Equal(pages, pdf.Pdf.NumberOfPages);
            foreach (var page in pdf.Pdf.GetPages())
            {
                var expected = $"Seite {page.Number} von {pages}";
                var lines = page.Letters.GroupBy(l => Math.Round(l.StartBaseLine.Y, 2)).Where(g => string.Concat(g.Select(l => l.Value)) == expected).ToList();
                // The last page belongs to another section, and the first one has another header.
                Assert.Equal(page.Number == 1 || page.Number == pages ? 1 : 2, lines.Count);
                foreach (var line in lines)
                {
                    var (left, right) = (line.First().StartBaseLine.X, line.Last().EndBaseLine.X);
                    var actual = alignment switch { HorizontalAlignment.Left => left - 20, HorizontalAlignment.Right => page.Width - 20 - right, _ => (left + right - page.Width) / 2 };
                    Assert.Equal(0, actual, 0.05);
                }
                Assert.Equal(20 + Style.Extent().Below, lines.Min(l => l.Key), 0.02);
            }
        }
    }

    [Fact]
    public void Counts_again_if_the_total_makes_a_footer_taller()
    {
        // With two digits the footer needs a second line on every page, and there is one line less for the text.
        var narrow = new BoxBlock(PageNumbers(" / "), new() { Width = Paragraph("Seite 9 / 9").MeasureWidth(Context()).Full });
        using var short9 = Write(Lines(81), Page with { Footer = narrow });
        Assert.Equal(9, short9.Pdf.NumberOfPages);

        using var pdf = Write(Lines(82), Page with { Footer = narrow });
        Assert.Equal(11, pdf.Pdf.NumberOfPages);
        Assert.All(pdf.Pdf.GetPages(), p => Assert.EndsWith("11", p.Text));
    }

    /// <summary>The column with the numbers must grow with them.</summary>
    [Fact]
    public void Page_numbers_in_a_footer_table_stay_on_one_line()
    {
        var footer = new TableBlock([new ColumnWidth.Share(1), new ColumnWidth.Content(Grows: false)], [],
            new RowList([new([new(Paragraph("Muster GmbH")), new(new ParagraphBlock([new PageNumberInline(Style), new TextInline("/", Style), new PageCountInline(Style)], HorizontalAlignment.Left))])]), [], new TableStyle());
        using var pdf = Write(Lines(200), Page with { Footer = footer });

        Assert.Equal(23, pdf.Pdf.NumberOfPages);
        for (var page = 1; page <= 23; page++) Assert.Equal($"Muster GmbH{page}/23", LinesOf(pdf, page)[^1]);
    }

    [Fact]
    public void Text_in_the_body_can_show_the_total_too()
    {
        using var pdf = Write(new StackBlock([PageNumbers(), .. Enumerable.Range(0, 30).Select(i => Paragraph($"{i}"))]), Page);
        Assert.StartsWith($"Seite 1 von {pdf.Pdf.NumberOfPages}", pdf.Pdf.GetPage(1).Text);
        Assert.Equal(3, pdf.Pdf.NumberOfPages);
    }

    [Fact]
    public void Gives_up_if_the_number_of_pages_never_settles()
    {
        var message = Assert.Throws<DocumentException>(() => Write(new Restless(), Page)).Message;
        Assert.Contains("number of pages", message);
    }

    [Fact]
    public void The_first_page_can_have_its_own_header()
    {
        using var pdf = Write(Lines(30), Page with { Header = Paragraph("Later"), FirstHeader = Paragraph("First\nwith three\nlines") });

        Assert.Equal(["First ", "with three ", "lines", "0"], LinesOf(pdf)[..4]);
        Assert.StartsWith("Later", pdf.Pdf.GetPage(2).Text);
        // Header and gap only take room on their own page: 160 - 42 - 10 = 108 points or 7 lines, then 160 - 14 - 10 = 136 or 9 lines.
        Assert.Equal("7", LinesOf(pdf, 2)[1]);
        Assert.Equal("16", LinesOf(pdf, 3)[1]);

        using var none = Write(Lines(15), Page with { Header = Paragraph("Later"), FirstHeader = new StackBlock([]) });
        Assert.Equal("11", LinesOf(none, 2)[1]);
    }

    /// <summary>The first page is empty below its header, but the next one has more room.</summary>
    [Fact]
    public void Content_that_fits_on_the_second_page_waits_for_it()
    {
        // The first page has 160 - 100 - 10 = 50 points for the content, the others have 160.
        var page = Page with { FirstHeader = new StackBlock([Paragraph("Cover"), new SpacerBlock(100 - Paragraph("Cover").Place(new(260, 100, true), Context()).Part!.Height)]) };
        using var pdf = Write(new StackBlock([new KeepTogetherBlock(Lines(8)), Paragraph("End")]), page);
        Assert.Equal(2, pdf.Pdf.NumberOfPages);
        Assert.Equal("Cover", pdf.Pdf.GetPage(1).Text);
        Assert.Equal("0", LinesOf(pdf, 2)[0]);

        // What can be divided begins on the first page.
        using var divided = Write(Lines(8), page);
        Assert.Equal(["Cover", "0", "1", "2"], LinesOf(divided));

        // A page break at the beginning still makes no empty page.
        using var broken = Write(new StackBlock([new PageBreakBlock(), Paragraph("Text")]), page);
        Assert.Equal(1, broken.Pdf.NumberOfPages);

        // Too high for any page: an error that names the page where it should have been.
        Assert.Contains("fake", Assert.Throws<DocumentException>(() => Write(new FakeBlock("x", 170), page)).Message);

        // The number of pages is still counted once if only the footer shows it.
        using var counted = Write(new StackBlock([new KeepTogetherBlock(Lines(6)), Paragraph("End")]), page with { Footer = PageNumbers() });
        Assert.EndsWith("Seite 1 von 2", counted.Pdf.GetPage(1).Text);

        // The header can also be a whole cover page.
        using var cover = Write(Lines(2), page with { FirstHeader = new StackBlock([Paragraph("Cover"), new SpacerBlock(130)]) });
        Assert.Equal(["Cover"], LinesOf(cover));
        Assert.Equal(["0", "1"], LinesOf(cover, 2));
    }

    [Fact]
    public void Refuses_headers_that_leave_no_room()
    {
        var message = Assert.Throws<DocumentException>(() => Write(Lines(1), Page with { Header = new FakeBlock("h", 70), Footer = new FakeBlock("f", 40) })).Message;
        Assert.All(["70", "40", "200"], size => Assert.Contains(size, message));
        Assert.Contains("header", Assert.Throws<DocumentException>(() => Write(Lines(1), Page with { Header = Lines(50) })).Message);
    }

    [Fact]
    public void Heading_errors_come_before_anything_is_sent()
    {
        var stream = new MemoryStream();
        ParagraphBlock Heading(int level) => new([new TextInline("Title", Style)], HorizontalAlignment.Left, level);
        var body = new StackBlock([Heading(1), Lines(500), Heading(3)]);

        Assert.Throws<DocumentException>(() => new DocumentLayout(body, Page, Context()).Write(Writer(stream)));

        Assert.Equal(0, stream.Length);
    }

    [Fact]
    public async Task Sends_pages_as_they_are_finished()
    {
        var expected = Bytes(Lines(300), Page with { Footer = PageNumbers() });

        var stream = new MemoryStream();
        await new DocumentLayout(Lines(300), Page with { Footer = PageNumbers() }, Context()).WriteAsync(Writer(stream), TestContext.Current.CancellationToken);
        Assert.Equal(expected, stream.ToArray());

        // Cancelled while page 5 is laid out: some pages are already sent, and no more follow.
        using var cancellation = new CancellationTokenSource();
        stream = new MemoryStream();
        var body = new StackBlock([.. Enumerable.Range(0, 300).Select(i => i == 40 ? (Block)new Cancelling(cancellation) : Paragraph($"{i}"))]);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new DocumentLayout(body, Page, Context()).WriteAsync(Writer(stream), cancellation.Token));
        Assert.InRange(stream.Length, 1, expected.Length / 2);
    }

    [Fact]
    public void Outlines_show_every_block()
    {
        var body = new StackBlock([Paragraph("a"), new BoxBlock(Paragraph("b"), new() { Padding = new(5) })]);
        int Areas(PageTemplate template)
        {
            using var pdf = Write(body, template);
            return PdfInspector.Text(pdf.Get<StreamToken>(pdf.Catalog, "Pages/Kids/0/Contents")).Split('\n').Count(l => l.EndsWith(" re", StringComparison.Ordinal));
        }

        Assert.Equal(0, Areas(Page));
        // Four sides each for the paragraph and the box.
        Assert.Equal(8, Areas(Page with { ShowOutlines = true }));
    }

    [Fact]
    public void Rows_that_end_exactly_at_the_bottom_make_no_empty_page()
    {
        // 0.1 cannot be stored exactly, so the sums are never quite right.
        for (var rows = 1; rows <= 40; rows++)
        {
            var body = new StackBlock([.. Enumerable.Range(0, rows * 100).Select(i => new FakeBlock("a", 1.6))]);
            Assert.Equal(rows, new DocumentLayout(body, Page, Context()).CountPages());
        }
    }

    private static StackBlock Lines(int count) => new([.. Enumerable.Range(0, count).Select(i => Paragraph(i.ToString(CultureInfo.InvariantCulture)))]);

    private static DocumentWriter Writer(Stream stream) => new(stream, SampleDocuments.Properties("Pages", "de-DE"));

    private static byte[] Bytes(Block body, PageTemplate template)
    {
        var stream = new MemoryStream();
        new DocumentLayout(body, template, Context()).Write(Writer(stream));
        return stream.ToArray();
    }

    private static PdfInspector Write(Block body, PageTemplate template) => new(Bytes(body, template));

    private static PdfInspector Write(IReadOnlyList<Section> sections)
    {
        var stream = new MemoryStream();
        new DocumentLayout(sections, Context()).Write(new DocumentWriter(stream, SampleDocuments.Properties("Totals", "de-DE")));
        return new(stream.ToArray());
    }

    /// <summary>Needs one page more if the total is even, so no total is ever right.</summary>
    private sealed class Restless : Block
    {
        public override string Description => "restless";
        public override WidthNeeds MeasureWidth(LayoutContext context) => default;
        public override Placement Place(Space space, LayoutContext context) => new FakeBlock("r", context.NeedPageCount() % 2 == 0 ? 450 : 300, step: 10).Place(space, context);
    }

    private sealed class Cancelling(CancellationTokenSource source) : Block
    {
        public override string Description => "cancelling";
        public override WidthNeeds MeasureWidth(LayoutContext context) => default;

        public override Placement Place(Space space, LayoutContext context)
        {
            source.Cancel();
            return new(new EmptyFragment(1), null);
        }
    }
}
