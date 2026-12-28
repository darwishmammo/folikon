using Folikon.Core.Documents;
using Folikon.Core.Tests;
using Folikon.Layout.Blocks;
using Folikon.Layout.Pages;
using Folikon.Layout.Text;
using Folikon.Tests.Shared;
using static Folikon.Layout.Tests.LayoutTest;

namespace Folikon.Layout.Tests.Paging;

/// <summary>Review focus: landscape pages between portrait ones, without blank pages.</summary>
public class SectionTests
{
    private static readonly PageTemplate Portrait = new(200, 300, new(20), null, null, null, 10), Landscape = new(300, 200, new(10), null, null, null, 10);

    [Fact]
    public void Each_section_has_its_own_pages()
    {
        Assert.Equal(["200x300:a", "300x200:b", "200x300:c"], Pages((Portrait, [Paragraph("a")]), (Landscape, [Paragraph("b")]), (Portrait, [Paragraph("c")])));
        // Two in a row, also with the same size.
        Assert.Equal(["300x200:a", "300x200:b"], Pages((Landscape, [Paragraph("a")]), (Landscape, [Paragraph("b")])));
        // A long section continues on pages of its own kind: 180 points are 12 lines.
        Assert.Equal(["200x300", "300x200", "300x200", "200x300"], Pages((Portrait, [Paragraph("a")]), (Landscape, [Lines(13)]), (Portrait, [Paragraph("c")])).Select(p => p.Split(':')[0]));
    }

    [Fact]
    public void Page_breaks_around_sections_make_no_blank_pages()
    {
        Block wall = new PageBreakBlock();
        Assert.Equal(["200x300:a", "300x200:b", "200x300:c"], Pages((Portrait, [Paragraph("a"), wall]), (Landscape, [wall, wall, Paragraph("b"), wall]), (Portrait, [wall, Paragraph("c"), wall])));
    }

    [Fact]
    public void Empty_sections_have_no_pages()
    {
        Assert.Equal(["200x300:a", "200x300:c"], Pages((Portrait, [Paragraph("a")]), (Landscape, []), (Portrait, [Paragraph("c")])));
        Assert.Equal(["200x300:a", "200x300:c"], Pages((Landscape, [Paragraph("")]), (Portrait, [Paragraph("a")]), (Landscape, [Paragraph(null), new PageBreakBlock()]), (Landscape, []), (Portrait, [Paragraph("c")]), (Landscape, [])));
        // A document needs a page, even if there is nothing on it.
        Assert.Equal(["300x200:"], Pages((Portrait, []), (Landscape, [Paragraph("")])));
        // Space is something.
        Assert.Equal(["200x300:a", "300x200:"], Pages((Portrait, [Paragraph("a")]), (Landscape, [new SpacerBlock(10)])));
    }

    [Fact]
    public void Page_numbers_continue_and_the_total_counts_all_sections()
    {
        var footer = new ParagraphBlock([new PageNumberInline(Style), new TextInline("/", Style), new PageCountInline(Style)], HorizontalAlignment.Right);
        var (portrait, landscape) = (Portrait with { Footer = footer }, Landscape with { Footer = footer });
        using var pdf = Write((portrait, [Paragraph("a")]), (landscape, [Lines(20)]), (landscape, []), (portrait, [Paragraph("c")]));
        Assert.Equal(["1/4", "2/4", "3/4", "4/4"], pdf.Pdf.GetPages().Select(p => p.Text[^3..]));
        // As wide as the content of each page.
        Assert.Equal([180, 290, 290, 180], pdf.Pdf.GetPages().Select(p => Math.Round(p.Letters[^1].EndBaseLine.X, 1)));
    }

    /// <summary>With 10 pages the footer needs a second line, on pages of both kinds.</summary>
    [Fact]
    public void The_total_settles_over_all_sections()
    {
        var narrow = new BoxBlock(new ParagraphBlock([new PageNumberInline(Style), new TextInline(" / ", Style), new PageCountInline(Style)], HorizontalAlignment.Left), new() { Width = Paragraph("9 / 9").MeasureWidth(Context()).Full });
        using var pdf = Write((Portrait with { Footer = narrow }, [Lines(80)]), (Landscape with { Footer = narrow }, [Lines(40)]), (Portrait with { Footer = narrow }, [Lines(20)]));
        Assert.True(pdf.Pdf.NumberOfPages >= 10);
        Assert.All(pdf.Pdf.GetPages(), p => Assert.EndsWith($"{pdf.Pdf.NumberOfPages}", p.Text));
    }

    [Fact]
    public void The_first_page_header_belongs_to_the_first_page_of_the_document()
    {
        var (portrait, landscape) = (Portrait with { Header = Paragraph("H"), FirstHeader = Paragraph("F") }, Landscape with { Header = Paragraph("L"), FirstHeader = Paragraph("G") });
        Assert.Equal(["300x200:G a", "200x300:H b", "300x200:L c"], Pages((landscape, [Paragraph("a")]), (portrait, [Paragraph("b")]), (landscape, [Paragraph("c")])));
        // An empty section does not use it up.
        Assert.Equal(["200x300:F b"], Pages((landscape, []), (portrait, [Paragraph("b")])));
    }

    private static StackBlock Lines(int count) => new([.. Enumerable.Range(0, count).Select(i => Paragraph($"{i}"))]);

    private static List<string> Pages(params (PageTemplate Template, Block[] Blocks)[] sections)
    {
        using var pdf = Write(sections);
        var pages = pdf.Pdf.GetPages().Select(p => $"{p.Width:0}x{p.Height:0}:{string.Join(' ', LinesOf(pdf, p.Number))}").ToList();
        Assert.Equal(pages.Count, new DocumentLayout(ToSections(sections), Context()).CountPages());
        return pages;
    }

    private static List<Section> ToSections((PageTemplate Template, Block[] Blocks)[] sections) => [.. sections.Select(s => new Section(new StackBlock(s.Blocks), s.Template))];

    private static PdfInspector Write(params (PageTemplate Template, Block[] Blocks)[] sections)
    {
        var stream = new MemoryStream();
        new DocumentLayout(ToSections(sections), Context()).Write(new DocumentWriter(stream, SampleDocuments.Properties("Sections", "de-DE")));
        return new PdfInspector(stream.ToArray());
    }
}
