using Folikon.Core.Documents;
using Folikon.Core.Fonts;
using Folikon.Tests.Shared;
using UglyToad.PdfPig.Tokens;

namespace Folikon.Core.Tests.Documents;

/// <summary>Most of what is checked here goes unnoticed by veraPDF, but links would not work or not be read out.</summary>
public class LinkTests
{
    private const double Height = 100;

    [Fact]
    public void A_link_is_connected_in_every_direction()
    {
        using var pdf = Write(document =>
        {
            // On the second page, so that numbers which count from the first one show.
            DrawParagraph(document, document.BeginPage(200, Height), "First page");
            var page = document.BeginPage(200, Height);
            var paragraph = DrawParagraph(document, page, "See ");
            var link = paragraph.AddChild(StructureType.Link);
            Draw(page, link, "here");
            page.AddLink(link, new LinkTarget.Web("https://example.org/a"), "To the example", 30, 40, 50, 12);
        });

        var page = pdf.Get(pdf.Catalog, "Pages/Kids/1");
        Assert.Equal("S", pdf.Name(page, "Tabs"));
        var annotation = Assert.Single(pdf.Get<ArrayToken>(page, "Annots").Data);
        Assert.Equal(("Annot", "Link", 4), (pdf.Name(annotation, "Type"), pdf.Name(annotation, "Subtype"), pdf.Number(annotation, "F")));
        Assert.Equal([30, Height - 40 - 12, 80, Height - 40], Numbers(pdf, annotation, "Rect"));
        Assert.Equal([0, 0, 0], Numbers(pdf, annotation, "Border"));
        Assert.Equal("To the example", pdf.Get<StringToken>(annotation, "Contents").Data);

        // The number of the annotation leads to its element, and the element to the annotation.
        var paragraph = pdf.Get(pdf.Catalog, "StructTreeRoot/K/K/1");
        var link = Assert.IsType<IndirectReferenceToken>(((ArrayToken)pdf.Get(paragraph, "K")).Data[1]);
        Assert.Equal("Link", pdf.Name(link, "S"));
        var parents = ParentTree(pdf);
        Assert.Equal(link.Data, Assert.IsType<IndirectReferenceToken>(parents[(int)pdf.Number(annotation, "StructParent")]).Data);
        Assert.Equal("OBJR", pdf.Name(link, "K/1/Type"));
        Assert.Equal(((IndirectReferenceToken)annotation).Data, Reference(pdf, link, "K/1", "Obj"));
        Assert.Equal(((IndirectReferenceToken)pdf.Get<ArrayToken>(pdf.Catalog, "Pages/Kids").Data[1]).Data, Reference(pdf, link, "K/1", "Pg"));

        // No number is used twice, and the text of each page still leads to its elements.
        Assert.Equal(3, parents.Count);
        Assert.Equal(3, pdf.Number(pdf.Catalog, "StructTreeRoot/ParentTreeNextKey"));
        foreach (var kid in new[] { 0, 1 })
        {
            var owners = (ArrayToken)pdf.Resolve(parents[(int)pdf.Number(pdf.Catalog, $"Pages/Kids/{kid}/StructParents")]);
            Assert.All(owners.Data, o => Assert.Equal("StructElem", pdf.Name(o, "Type")));
        }
    }

    [Fact]
    public void Web_links_open_the_address_and_places_the_destination()
    {
        using var pdf = Write(document =>
        {
            var page = document.BeginPage(200, Height);
            var paragraph = DrawParagraph(document, page, "Links ");
            AddLink(page, paragraph, new LinkTarget.Web("https://example.org/größe?a=(1) 2"));
            AddLink(page, paragraph, new LinkTarget.Place("Übersicht"));
            page.AddDestination("Übersicht", 20);
        });

        var web = pdf.Get(pdf.Catalog, "Pages/Kids/0/Annots/0/A");
        Assert.Equal(("URI", "https://example.org/gr%C3%B6%C3%9Fe?a=(1)%202"), (pdf.Name(web, "S"), pdf.Get<StringToken>(web, "URI").Data));
        Assert.Equal("Übersicht", pdf.Get<HexToken>(pdf.Catalog, "Pages/Kids/0/Annots/1/Dest").Data);
    }

    /// <summary>No validator notices a link to nowhere.</summary>
    [Fact]
    public void Every_destination_exists()
    {
        var message = Assert.Throws<DocumentException>(() => Write(document =>
        {
            var page = document.BeginPage(200, Height);
            AddLink(page, DrawParagraph(document, page, "a"), new LinkTarget.Place("appendix"));
            page.AddDestination("Appendix", 10);
        })).Message;
        Assert.Contains("'appendix'", message);

        message = Assert.Throws<DocumentException>(() => Write(document =>
        {
            DrawParagraph(document, document.BeginPage(200, Height), "a");
            document.SetOutline([new("Title", 1, "nowhere")], isOpen: false);
        })).Message;
        Assert.Contains("'nowhere'", message);
    }

    [Fact]
    public void Destinations_are_sorted_and_point_to_their_page()
    {
        using var pdf = Write(document =>
        {
            foreach (var names in new[] { new[] { "ä", "b" }, ["a", "B"] })
            {
                var page = document.BeginPage(200, Height);
                DrawParagraph(document, page, "a");
                foreach (var (i, name) in names.Index()) page.AddDestination(name, 10 + 20 * i);
            }
        }, new EmbeddedFile("a.txt", new byte[] { 1 }, "text/plain", "Text", "Data"));

        var names = pdf.Get<ArrayToken>(pdf.Catalog, "Names/Dests/Names").Data;
        // Readers search by bytes, and text that is not plain begins with 0xFE.
        Assert.Equal(["B", "a", "b", "ä"], names.Where((_, i) => i % 2 == 0).Select(n => pdf.Resolve(n) is StringToken s ? s.Data : ((HexToken)n).Data));
        var kids = pdf.Get<ArrayToken>(pdf.Catalog, "Pages/Kids").Data;
        foreach (var (i, (page, y)) in new[] { (1, 30), (1, 10), (0, 30), (0, 10) }.Index())
        {
            var destination = (ArrayToken)pdf.Resolve(names[2 * i + 1]);
            Assert.Equal(((IndirectReferenceToken)kids[page]).Data, ((IndirectReferenceToken)destination.Data[0]).Data);
            Assert.Equal("XYZ", ((NameToken)destination.Data[1]).Data);
            Assert.IsType<NullToken>(destination.Data[2]);
            Assert.Equal(Height - y, ((NumericToken)destination.Data[3]).Double);
            Assert.IsType<NullToken>(destination.Data[4]);
        }
        // Both kinds of names have their place.
        Assert.Equal(2, pdf.Get<ArrayToken>(pdf.Catalog, "Names/EmbeddedFiles/Names").Data.Count);

        Assert.Contains("'a'", Assert.Throws<DocumentException>(() => Write(document =>
        {
            var page = document.BeginPage(200, Height);
            page.AddDestination("a", 1);
            page.AddDestination("a", 2);
        })).Message);
    }

    /// <summary>The header of a table on its second page was already read, and its links would be read twice.</summary>
    [Fact]
    public void Repeated_content_has_no_links()
    {
        using var pdf = Write(document =>
        {
            var page = document.BeginPage(200, Height);
            var paragraph = DrawParagraph(document, page, "a");
            AddLink(page, paragraph, new LinkTarget.Web("https://example.org/"));
            page = document.BeginPage(200, Height);
            page.IsRepeated = true;
            page.AddLink(paragraph.Items[1].Child!, new LinkTarget.Web("https://example.org/"), "Again", 1, 1, 1, 1);
        });
        Assert.Equal([true, false], pdf.Get<ArrayToken>(pdf.Catalog, "Pages/Kids").Data.Select(p => ((DictionaryToken)pdf.Resolve(p)).ContainsKey(NameToken.Annots)));
        Assert.False(((DictionaryToken)pdf.Get(pdf.Catalog, "Pages/Kids/1")).Data.ContainsKey("StructParents"));
    }

    [Fact]
    public void A_page_with_only_a_link_gets_no_number_for_text()
    {
        using var pdf = Write(document =>
        {
            var page = document.BeginPage(200, Height);
            var link = document.Root.AddChild(StructureType.Paragraph).AddChild(StructureType.Link);
            page.AddLink(link, new LinkTarget.Web("https://example.org/"), "Picture", 1, 1, 10, 10);
        });
        Assert.False(((DictionaryToken)pdf.Get(pdf.Catalog, "Pages/Kids/0")).Data.ContainsKey("StructParents"));
        Assert.Equal(0, pdf.Number(pdf.Catalog, "Pages/Kids/0/Annots/0/StructParent"));
        Assert.Single(ParentTree(pdf));
    }

    [Fact]
    public void Wrong_links_are_refused()
    {
        var document = new DocumentWriter(new MemoryStream(), SampleDocuments.Properties("Links", "en"));
        var page = document.BeginPage(200, Height);
        var web = new LinkTarget.Web("https://example.org/");
        var link = document.Root.AddChild(StructureType.Link);
        Assert.Throws<ArgumentException>(() => page.AddLink(document.Root.AddChild(StructureType.Paragraph), web, "a", 1, 1, 1, 1));
        Assert.Throws<ArgumentException>(() => page.AddLink(StructureElement.NewDocument().AddChild(StructureType.Link), web, "a", 1, 1, 1, 1));
        Assert.Throws<ArgumentException>(() => page.AddLink(link, web, " ", 1, 1, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => page.AddLink(link, web, "a", 1, 1, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => page.AddLink(link, web, "a", double.NaN, 1, 1, 1));
        Assert.Contains("40000", Assert.Throws<DocumentException>(() => page.AddLink(link, new LinkTarget.Web("https://example.org/" + new string('a', 40_000 - 20)), "a", 1, 1, 1, 1)).Message);
        Assert.Throws<DocumentException>(() => page.AddLink(link, web, new string('ä', 20_000), 1, 1, 1, 1));
    }

    [Fact]
    public void Text_without_an_area_is_not_called_a_link()
    {
        using var pdf = Write(document => Draw(document.BeginPage(200, Height), document.Root.AddChild(StructureType.Paragraph).AddChild(StructureType.Link), "a"));
        Assert.Equal("Span", pdf.Name(pdf.Catalog, "StructTreeRoot/K/K/0/K/0/S"));
    }

    private static double[] Numbers(PdfInspector pdf, IToken start, string path) => [.. pdf.Get<ArrayToken>(start, path).Data.Select(n => ((NumericToken)n).Double)];

    private static object Reference(PdfInspector pdf, IToken start, string path, string key) => Assert.IsType<IndirectReferenceToken>(((DictionaryToken)pdf.Get(start, path)).Data[key]).Data;

    private static Dictionary<int, IToken> ParentTree(PdfInspector pdf)
    {
        var numbers = pdf.Get<ArrayToken>(pdf.Catalog, "StructTreeRoot/ParentTree/Nums").Data;
        var keys = numbers.Where((_, i) => i % 2 == 0).Select(k => ((NumericToken)k).Int).ToList();
        Assert.Equal(keys.Order(), keys);
        return keys.Index().ToDictionary(k => k.Item, k => numbers[2 * k.Index + 1]);
    }

    private static void AddLink(PageCanvas page, StructureElement paragraph, LinkTarget target)
    {
        var link = paragraph.AddChild(StructureType.Link);
        Draw(page, link, "link");
        page.AddLink(link, target, "Description", 10, 10, 20, 10);
    }

    private static StructureElement DrawParagraph(DocumentWriter document, PageCanvas page, string text)
    {
        var paragraph = document.Root.AddChild(StructureType.Paragraph);
        Draw(page, paragraph, text);
        return paragraph;
    }

    private static void Draw(PageCanvas page, StructureElement element, string text) =>
        page.DrawText(element, 10, 50, 12, default, Assert.Single(SampleDocuments.Shape(DefaultFonts.Regular, text, "en")));

    private static PdfInspector Write(Action<DocumentWriter> draw, params EmbeddedFile[] files)
    {
        var stream = new MemoryStream();
        var document = new DocumentWriter(stream, SampleDocuments.Properties("Links", "en") with { Files = files });
        draw(document);
        document.Finish();
        return new PdfInspector(stream.ToArray());
    }
}
