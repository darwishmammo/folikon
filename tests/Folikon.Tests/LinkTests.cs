using Folikon.Core.Tests;
using UglyToad.PdfPig.Tokens;

namespace Folikon.Tests;

public class LinkTests
{
    [Fact]
    public void Only_safe_addresses_are_allowed()
    {
        Assert.All(["https://www.example.org/a?b=1#c", "http://example.org", "mailto:info@example.org?subject=Hi", "tel:+4922155501", "HTTPS://EXAMPLE.ORG/"], a => Assert.Equal(a, Address(a)));
        Assert.Equal("https://www.example.org/", Address("  https://www.example.org/ "));
        // Browsers want other names of hosts than people do.
        Assert.Equal("https://xn--mnchen-3ya.example/stra%C3%9Fe?a=%C3%A4#%C3%B6", Address("https://münchen.example/straße?a=ä#ö"));
        Assert.Equal("https://user@xn--mnchen-3ya.example:8080/", Address("https://user@münchen.example:8080/"));
        // Mail programs want no slashes, and only the part after the @ is the name of a host.
        Assert.Equal("mailto:info@example.de?subject=R%C3%BCckfrage%20zur%20Rechnung%205", Address("mailto:info@example.de?subject=Rückfrage zur Rechnung 5"));
        Assert.Equal("mailto:j%C3%B6rg@xn--mnchen-3ya.example,a@example.de?cc=b@example.de&body=100%25%20%E2%82%AC", Address("mailto:jörg@münchen.example, a@example.de?cc=b@example.de&body=100%25 €"));
        Assert.Equal("mailto:a@example.de?subject=5%25%20Rabatt", Address("mailto:a@example.de?subject=5% Rabatt"));
        Assert.Equal("mailto:?subject=%C3%84nderung", Address("mailto:?subject=Änderung"));
        Assert.Equal("tel:+4922155501", Address("tel:+49 221 555 01"));

        Assert.All(["javascript:alert(1)", "file:///c:/x", "ftp://example.org/", "data:text/html,a", "", " ", "/page", "https://", "C:\\file.txt", "mailto:", "mailto:info", "mailto:info@", "mailto:@example.org", "mailto:a@example.org,", "tel:", "tel:abc"],
            a => Assert.All([$"'{a}'", "https"], part => Assert.Contains(part, Assert.Throws<DocumentException>(() => Address(a)).Message)));
        Assert.Contains("'https://www.example.org'", Assert.Throws<DocumentException>(() => Address("www.example.org")).Message);
        Assert.Contains("'mailto:info@example.org'", Assert.Throws<DocumentException>(() => Address("info@example.org")).Message);

        static string Address(string address)
        {
            using var pdf = Create(doc => doc.Paragraph("a").Link(address));
            return pdf.Get<StringToken>(pdf.Catalog, "Pages/Kids/0/Annots/0/A/URI").Data;
        }
    }

    [Fact]
    public void The_description_is_the_text_unless_you_give_one()
    {
        using var pdf = Create(doc =>
        {
            doc.Paragraph(p => p.Text("See the ").Text("office\nof  statistics").Link("https://example.org/").Text(" or ").Text("this").Link("https://example.org/b", "Größen, as a table"));
            doc.Paragraph("Whole paragraph").Link("https://example.org/", "All of it");
            doc.Heading("Up").LinkTo("end").Anchor("end");
        });
        var annotations = pdf.Get<ArrayToken>(pdf.Catalog, "Pages/Kids/0/Annots").Data;
        Assert.Equal(["office of statistics", "office of statistics", "Größen, as a table", "All of it", "Up"], annotations.Select(a => pdf.Get(a, "Contents") is StringToken s ? s.Data : ((HexToken)pdf.Get(a, "Contents")).Data));
    }

    [Fact]
    public void Links_have_their_own_look()
    {
        using var pdf = Create(doc =>
        {
            doc.Theme(new Theme { Links = Color.FromHex("#0000FF") });
            doc.Paragraph(p => p.Text("a").Text("b").Link("https://example.org/").Text("c").Link("https://example.org/").Color(Color.FromHex("#FF0000")));
            doc.Paragraph("d").Color(Color.FromHex("#00FF00"));
        });
        var page = pdf.Pdf.GetPage(1);
        Assert.Equal([(0, 0, 1), (1, 0, 0), (0, 1, 0)], page.Letters.Where(l => l.Value is "b" or "c" or "d").Select(l => l.Color.ToRGBValues()));
        Assert.Equal([(0, 0, 1), (1, 0, 0)], page.Paths.Select(p => p.FillColor!.ToRGBValues()));
    }

    [Fact]
    public void Links_to_missing_anchors_are_refused_before_saving()
    {
        var stream = new MemoryStream();
        var document = Pdf.Create(doc =>
        {
            Start(doc);
            foreach (var name in new[] { "regions", "appendix", "Appendix B", "sources" }) doc.Paragraph(name).Anchor(name);
            doc.Paragraph(p => p.Text("Details in ").Text("Appendix").LinkTo("apendix"));
        });
        var message = Assert.Throws<DocumentException>(() => document.Save(stream)).Message;
        Assert.Equal(0, stream.Length);
        Assert.All(["'apendix'", "'appendix'", "'Appendix B'"], part => Assert.Contains(part, message));

        Assert.Contains("doc.Heading", Refused(doc => doc.Paragraph("a").LinkTo("b")));
        Assert.Contains("'a'", Refused(doc => { doc.Paragraph("1").Anchor("a"); doc.Box(b => b.Paragraph("2").Anchor("a")); }));
        // Text from a database can be missing. Then the place does not exist.
        Assert.Contains("empty", Refused(doc => { doc.Paragraph((string?)null).Anchor("a"); doc.Paragraph("b").LinkTo("a"); }));
        Create(doc => { doc.Paragraph((string?)null).Anchor("a"); doc.Paragraph("b"); }).Dispose();
        Assert.Throws<DocumentException>(() => Create(doc => doc.Paragraph("a").Anchor(" ")));
        Assert.Throws<DocumentException>(() => Create(doc => doc.Paragraph("a").LinkTo("")));

        static string Refused(Action<DocumentBuilder> build) => Assert.Throws<DocumentException>(() => Create(build)).Message;
    }

    /// <summary>PDF/UA wants every link in the reading order, but screen readers skip headers and footers.</summary>
    [Fact]
    public void Links_in_headers_and_footers_are_plain_text()
    {
        var document = Pdf.Create(doc =>
        {
            Start(doc).Footer(f => { f.Paragraph("www.example.org").Link("https://www.example.org/"); f.Paragraph("Top").LinkTo("top"); });
            doc.Header(f => f.Paragraph(p => p.Text("Mail").Link("mailto:a@example.org")).Anchor("header"));
            doc.Paragraph("a").Anchor("top");
            doc.PageBreak();
            doc.Paragraph("b");
        });
        using var pdf = new PdfInspector(document.ToArray());
        Assert.Contains("www.example.org", pdf.Pdf.GetPage(2).Text);
        Assert.All(pdf.Get<ArrayToken>(pdf.Catalog, "Pages/Kids").Data, p => Assert.False(((DictionaryToken)pdf.Resolve(p)).Data.ContainsKey("Annots")));
        Assert.Empty(pdf.Pdf.GetPages().SelectMany(p => p.Paths));
        var warning = Assert.Single(document.Warnings);
        Assert.Equal("FOL012", warning.Code);
        Assert.Contains("footer", warning.Message);
    }

    [Fact]
    public void Ligatures_at_the_edge_of_a_link_are_whole()
    {
        using var pdf = Create(doc => doc.Paragraph(p => p.Text("Tref").Text("fer").Link("https://example.org/").Text("fi")));
        var letters = pdf.Pdf.GetPage(1).Letters;
        Assert.Equal("Trefferfi", string.Concat(letters.Select(l => l.Value)));
        var area = pdf.Get<ArrayToken>(pdf.Catalog, "Pages/Kids/0/Annots/0/Rect").Data.Select(n => ((NumericToken)n).Double).ToList();
        var link = letters.SkipWhile(l => l.StartBaseLine.X < area[0] - 0.01).TakeWhile(l => l.EndBaseLine.X <= area[2] + 0.01).ToList();
        Assert.Equal("fer", string.Concat(link.Select(l => l.Value)));
    }

    [Fact]
    public void Null_is_refused_by_name()
    {
        AssertNamed("address", doc => doc.Paragraph("a").Link(null!));
        AssertNamed("address", doc => doc.Paragraph(p => p.Text("a").Link(null!)));
        AssertNamed("anchor", doc => doc.Paragraph("a").LinkTo(null!));
        AssertNamed("anchor", doc => doc.Paragraph(p => p.Text("a").LinkTo(null!)));
        AssertNamed("name", doc => doc.Paragraph("a").Anchor(null!));

        static void AssertNamed(string name, Action<DocumentBuilder> build) => Assert.Equal(name, Assert.Throws<ArgumentNullException>(() => Create(build)).ParamName);
    }

    private static DocumentBuilder Start(DocumentBuilder doc) => doc.Title("Links").Culture("en-GB").Created(new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero));

    private static PdfInspector Create(Action<DocumentBuilder> build) => new(Pdf.Create(doc => build(Start(doc))).ToArray());
}
