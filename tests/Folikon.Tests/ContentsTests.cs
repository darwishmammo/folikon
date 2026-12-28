using Folikon.Core.Tests;
using UglyToad.PdfPig.Tokens;

namespace Folikon.Tests;

public class ContentsTests
{
    [Fact]
    public void The_heading_of_the_contents_is_not_listed()
    {
        using var pdf = Create(doc =>
        {
            doc.Heading("Contents");
            doc.TableOfContents(levels: 2);
            doc.PageBreak();
            doc.Heading("Regions");
            doc.Heading("South", 2);
            doc.Heading("Cities", 3);
            doc.PageBreak();
            doc.Heading("Größe").Language("de").Anchor("size");
        });
        var tags = Tag.Read(pdf);
        Assert.Equal(["Regions2", "South2", "Größe3"], tags.OfType("TOCI").Select(t => t.AllText));
        Assert.Equal("de", pdf.Get<StringToken>(tags.OfType("TOCI").Last().OfType("Span").Single().Element, "Lang").Data);
        // Readers open the bookmarks for documents that are long enough for contents.
        Assert.Equal("UseOutlines", pdf.Name(pdf.Catalog, "PageMode"));
        Assert.True(pdf.Pdf.TryGetBookmarks(out var bookmarks));
        Assert.Equal(["Contents", "Regions", "Größe"], bookmarks.Roots.Select(r => r.Title));
    }

    [Fact]
    public void Contents_can_be_changed()
    {
        static void Content(DocumentBuilder doc) { doc.PageBreak(); doc.Heading("Eins"); doc.Heading("Zwei", 2); }
        using var plain = Create(doc => { doc.NoBookmarks(); doc.TableOfContents().Dots(false).FirstLevelBold(false); Content(doc); });
        Assert.DoesNotContain(".", plain.Pdf.GetPage(1).Text);
        Assert.DoesNotContain(plain.Pdf.GetPage(1).Letters, l => l.FontName!.Contains("Bold", StringComparison.Ordinal));
        Assert.Equal(2, plain.Pdf.GetPage(1).Letters.Count(l => l.Value == "2"));
        Assert.False(plain.Catalog.Data.ContainsKey("Outlines"));

        using var usual = Create(doc => { doc.TableOfContents(); Content(doc); });
        Assert.Contains(". . .", usual.Pdf.GetPage(1).Text);
        Assert.Contains(usual.Pdf.GetPage(1).Letters, l => l.FontName!.Contains("Bold", StringComparison.Ordinal));
        using var bold = Create(doc => { doc.TableOfContents(levels: 1).FirstLevelBold(true); Content(doc); });
        Assert.All(bold.Pdf.GetPage(1).Letters.Where(l => l.Value != "." && l.Value != " "), l => Assert.Contains("Bold", l.FontName));
    }

    /// <summary>French books and reports often have them there.</summary>
    [Fact]
    public void Contents_at_the_end_list_everything_before()
    {
        using var pdf = Create(doc =>
        {
            doc.Heading("Introduction");
            doc.PageBreak();
            doc.Heading("Régions");
            doc.Heading("Sud", 2);
            doc.PageBreak();
            doc.Heading("Table des matières");
            doc.TableOfContents();
        });
        Assert.Equal(["Introduction1", "Régions2", "Sud2"], Tag.Read(pdf).OfType("TOCI").Select(t => t.AllText));
        // Without a title of their own, every heading before them is listed.
        using var untitled = Create(doc => { doc.Heading("Un"); doc.Paragraph("Texte"); doc.TableOfContents(); });
        Assert.Equal(["Un1"], Tag.Read(untitled).OfType("TOCI").Select(t => t.AllText));
    }

    [Fact]
    public void Contents_can_be_in_a_column()
    {
        using var pdf = Create(doc =>
        {
            doc.Row(r => { r.Fit(c => c.TableOfContents()); r.Item(c => c.Paragraph("Text")); });
            doc.Heading("One heading with a longer title");
        });
        Assert.Equal("One heading with a longer title1", Tag.Read(pdf).OfType("TOCI").Single().AllText);
    }

    [Fact]
    public void Mistakes_are_named()
    {
        Assert.Contains("doc.Heading", Assert.Throws<DocumentException>(() => Create(doc => { doc.Heading("Contents"); doc.TableOfContents(); })).Message);
        Assert.Contains("doc.Heading", Assert.Throws<DocumentException>(() => Create(doc => { doc.Heading("a"); doc.TableOfContents(levels: 1); doc.Heading("b", 2); })).Message);
        Assert.All([0, 7], l => Assert.Contains($"{l}", Assert.Throws<DocumentException>(() => Create(doc => doc.TableOfContents(l))).Message));
        Assert.Contains("header", Assert.Throws<DocumentException>(() => Create(doc => { doc.Header(h => h.TableOfContents()); doc.Heading("a"); })).Message);
    }

    private static PdfInspector Create(Action<DocumentBuilder> build) => new(Pdf.Create(doc =>
    {
        doc.Title("Contents").Culture("en-GB").Created(new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero));
        build(doc);
    }).ToArray());
}
