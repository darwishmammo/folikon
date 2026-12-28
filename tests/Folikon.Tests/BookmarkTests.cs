using Folikon.Core.Tests;
using UglyToad.PdfPig.Outline;
using UglyToad.PdfPig.Tokens;

namespace Folikon.Tests;

public class BookmarkTests
{
    [Fact]
    public void Headings_become_bookmarks()
    {
        using var pdf = Create(doc =>
        {
            doc.Heading("Report").Anchor("heading-2");
            doc.Paragraph("Text");
            doc.Box(b => b.Heading("Größe\nund  Gewicht", 2)).Padding(10);
            doc.Heading(null + "", 2);
            doc.PageBreak();
            doc.Table(t => { t.HeaderRow(r => r.Cell("a")); t.Row(r => r.Cell(c => c.Heading("In a table", 3))); });
            doc.Heading("End");
        });

        Assert.True(pdf.Pdf.TryGetBookmarks(out var bookmarks));
        Assert.Equal("Report(Größe und Gewicht(In a table)) End", string.Join(" ", bookmarks.Roots.Select(Show)));
        Assert.False(pdf.Catalog.Data.ContainsKey("PageMode"));

        // Each one leads to the top of its heading.
        var nodes = bookmarks.GetNodes().Cast<DocumentBookmarkNode>().ToList();
        Assert.Equal([1, 1, 2, 2], nodes.Select(n => n.PageNumber));
        foreach (var (node, letter) in nodes.Zip(["R", "G", "I", "E"]))
        {
            var top = pdf.Pdf.GetPage(node.PageNumber).Letters.First(l => l.Value == letter);
            Assert.InRange(node.Destination.Coordinates.Top!.Value - top.StartBaseLine.Y, top.PointSize, 1.4 * top.PointSize);
        }

        static string Show(BookmarkNode node) => node.Children.Count == 0 ? node.Title : $"{node.Title}({string.Join(" ", node.Children.Select(Show))})";
    }

    /// <summary>The PDF standard for archives limits texts to 32,767 bytes.</summary>
    [Fact]
    public void Very_long_headings_are_cut()
    {
        using var pdf = Create(doc => { doc.Heading(new string('ä', 20_000)).Size(6); doc.Heading("b"); });
        Assert.True(pdf.Pdf.TryGetBookmarks(out var bookmarks));
        Assert.InRange(bookmarks.Roots[0].Title.Length, 100, 1001);
        Assert.EndsWith("…", bookmarks.Roots[0].Title);
    }

    [Fact]
    public void Headings_in_two_styles_give_their_plain_text()
    {
        using var pdf = Create(doc => { doc.Heading("One"); doc.Heading("Two").Italic().Color(Color.FromHex("#FF0000")); });
        Assert.True(pdf.Pdf.TryGetBookmarks(out var bookmarks));
        Assert.Equal(["One", "Two"], bookmarks.Roots.Select(r => r.Title));
    }

    [Fact]
    public void One_heading_is_enough_for_bookmarks()
    {
        // Checkers such as PAC ask for bookmarks as soon as there is a heading. Headings in headers and footers are on every page, and lead nowhere.
        using var pdf = Create(doc => { doc.Header(h => h.Heading("Company")); doc.Heading("Invoice"); doc.Heading(" "); doc.Paragraph("Text"); });
        Assert.True(pdf.Pdf.TryGetBookmarks(out var bookmarks));
        Assert.Equal(["Invoice"], bookmarks.Roots.Select(r => r.Title));
        using var none = Create(doc => doc.Paragraph("Text"));
        Assert.False(none.Catalog.Data.ContainsKey("Outlines"));
        Assert.False(none.Catalog.Data.ContainsKey("Names"));
    }

    [Fact]
    public void Bookmarks_can_be_switched_off()
    {
        using var pdf = Create(doc => { doc.NoBookmarks(); doc.Heading("a"); doc.Heading("b").Anchor("b"); });
        Assert.False(pdf.Catalog.Data.ContainsKey("Outlines"));
        Assert.Equal(2, pdf.Get<ArrayToken>(pdf.Catalog, "Names/Dests/Names").Data.Count);
    }

    private static PdfInspector Create(Action<DocumentBuilder> build) => new(Pdf.Create(doc =>
    {
        doc.Title("Bookmarks").Culture("en-GB").Created(new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero));
        build(doc);
    }).ToArray());
}
