using System.Reflection;
using Folikon.Core.Tests;
using UglyToad.PdfPig.Outline;

namespace Folikon.Tests;

public class SectionTests
{
    [Fact]
    public void Landscape_pages_between_portrait_ones()
    {
        using var pdf = Create(doc =>
        {
            doc.Footer(f => f.PageNumbers("{0} von {1}").AlignRight());
            doc.Header(h => h.Paragraph("Kopf"));
            doc.Paragraph("a");
            doc.Section(s =>
            {
                s.Page(PageSize.A4.Landscape()).Margins(12.Mm).Footer(f => f.Paragraph("Anhang").AlignRight());
                s.Paragraph("b");
            });
            doc.Section(s => s.Paragraph("c"));
            doc.Paragraph("d");
            // Settings of the document count for all sections, whenever they are made.
            doc.Margins(30.Mm);
        });

        var pages = pdf.Pdf.GetPages().ToList();
        Assert.Equal([(595, 842), (842, 595), (595, 842), (595, 842)], pages.Select(p => ((int)Math.Round(p.Width), (int)Math.Round(p.Height))));
        Assert.Equal(["Kopfa1 von 4", "KopfbAnhang", "Kopfc3 von 4", "Kopfd4 von 4"], pages.Select(p => p.Text));
        double[] margins = [30, 12, 30, 30];
        foreach (var (page, margin) in pages.Zip(margins))
        {
            Assert.Equal(margin.Mm.Points, page.Letters[0].StartBaseLine.X, 0.02);
            Assert.Equal(page.Width - margin.Mm.Points, page.Letters[^1].EndBaseLine.X, 0.02);
        }
    }

    [Fact]
    public void Contents_and_bookmarks_lead_into_sections()
    {
        using var pdf = Create(doc =>
        {
            doc.TableOfContents();
            doc.Heading("One");
            doc.Paragraph("See the table").LinkTo("table");
            doc.Section(s => { s.Page(PageSize.A5.Landscape()).Margins(top: 5.Mm, right: 6.Mm, bottom: 7.Mm, left: 8.Mm); s.Heading("Two").Anchor("table"); s.PageBreak(); s.Heading("Three", 2); });
            doc.Heading("Four");
        });
        Assert.Equal(["One1", "Two2", "Three3", "Four4"], Tag.Read(pdf).OfType("TOCI").Select(t => t.AllText));
        Assert.True(pdf.Pdf.TryGetBookmarks(out var bookmarks));
        Assert.Equal([1, 2, 3, 4], bookmarks.GetNodes().Cast<DocumentBookmarkNode>().Select(n => n.PageNumber));
        Assert.Equal(8.Mm.Points, pdf.Pdf.GetPage(2).Letters[0].StartBaseLine.X, 0.02);
    }

    /// <summary>Pages can only change between the blocks of the document, so nothing else offers it.</summary>
    [Fact]
    public void A_section_inside_something_else_does_not_exist()
    {
        var methods = typeof(DocumentBuilder).Assembly.GetExportedTypes().SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)).Where(m => m.Name == "Section");
        Assert.Equal(typeof(DocumentBuilder), Assert.Single(methods).DeclaringType);
    }

    [Fact]
    public void Margins_must_leave_room()
    {
        var message = Assert.Throws<DocumentException>(() => Create(doc => doc.Section(s => s.Page(PageSize.A5.Landscape()).Margins(100.Mm).Paragraph("a")))).Message;
        Assert.All(["top and bottom", "200 mm", "148 mm"], part => Assert.Contains(part, message));
        Assert.Equal("size", Assert.Throws<ArgumentNullException>(() => Create(doc => doc.Section(s => s.Page(null!)))).ParamName);
        Assert.Equal("content", Assert.Throws<ArgumentNullException>(() => Create(doc => doc.Section(null!))).ParamName);
        Assert.Throws<ArgumentOutOfRangeException>(() => Create(doc => doc.Section(s => s.Margins(-1))));
    }

    [Fact]
    public void A_document_with_only_empty_sections_is_empty()
    {
        Assert.Contains("empty", Assert.Throws<DocumentException>(() => Create(doc => doc.Section(_ => { }))).Message);
        using var pdf = Create(doc => { doc.Section(_ => { }); doc.Section(s => s.Paragraph("a")); doc.Section(s => s.Paragraph((string?)null)); });
        Assert.Equal("a", Assert.Single(pdf.Pdf.GetPages()).Text);
    }

    private static PdfInspector Create(Action<DocumentBuilder> build) => new(Pdf.Create(doc =>
    {
        doc.Title("Sections").Culture("de-DE").Created(new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero));
        build(doc);
    }).ToArray());
}
