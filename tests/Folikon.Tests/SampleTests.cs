using Folikon.Core.Tests;
using Folikon.Samples;
using UglyToad.PdfPig.Outline;
using UglyToad.PdfPig.Tokens;

namespace Folikon.Tests;

/// <summary>The long samples: every number in the contents, every link and every bookmark has to be right.</summary>
public class SampleTests
{
    public static TheoryData<string> Samples => ["report", "languages"];

    [Theory, MemberData(nameof(Samples))]
    public void Contents_links_and_bookmarks_lead_to_their_headings(string sample)
    {
        var document = sample == "report" ? ReportSample.Create() : LanguagesSample.Create();
        using var pdf = new PdfInspector(document.ToArray());
        Assert.Empty(document.Warnings);
        Assert.InRange(pdf.Pdf.NumberOfPages, sample == "report" ? 50 : 25, 70);

        var tags = Tag.Read(pdf);
        var headings = tags.All.Where(t => t.Type is ['H', _]).Select(h => (Text: Plain(h.AllText), h.All.First(t => t.Page > 0).Page)).ToList();
        var listed = tags.OfType("TOCI").Select(t => t.OfType("Link").Single()).Select(l => (Text: Plain(l.OfType("Span").Single().Text), Page: int.Parse(l.Text), Target: l.Areas[0])).ToList();
        // The heading of the contents, and in the other sample the title, are not listed.
        Assert.Equal(headings[1..], listed.Select(l => (l.Text, l.Page)));

        var places = Places(pdf);
        var kids = pdf.Get<ArrayToken>(pdf.Catalog, "Pages/Kids").Data.Select(k => ((IndirectReferenceToken)k).Data).ToList();
        Assert.All(listed, l => Assert.Equal(l.Page, places[NameOf(pdf, l.Target)].Page));

        Assert.True(pdf.Pdf.TryGetBookmarks(out var bookmarks));
        var nodes = bookmarks.GetNodes().Cast<DocumentBookmarkNode>().ToList();
        Assert.Equal(headings, nodes.Select(n => (Plain(n.Title), n.PageNumber)));

        // Links between parts of the text: all of them lead to the place whose name they show.
        var links = tags.OfType("Link").Where(l => l.Areas[0].Data.ContainsKey("Dest")).ToList();
        Assert.True(links.Count > listed.Count + 5);
        foreach (var link in links.Skip(listed.Count).Where(l => !l.AllText.StartsWith("Zurück", StringComparison.Ordinal) && !l.AllText.StartsWith("Back", StringComparison.Ordinal)))
        {
            var (page, _) = places[NameOf(pdf, link.Areas[0])];
            Assert.Contains(headings, h => h.Page == page && h.Text.StartsWith(Plain(link.AllText), StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Each_part_of_the_languages_sample_has_its_language()
    {
        using var pdf = new PdfInspector(LanguagesSample.Create().ToArray());
        var headings = Tag.Read(pdf).OfType("H2").ToList();
        Assert.Equal(LanguagesSample.Languages.Where(l => l.Culture != "en-IE").Select(l => l.Culture[..2]), headings.Where(h => h.Element.Data.ContainsKey("Lang")).Select(h => pdf.Get<StringToken>(h.Element, "Lang").Data).Where(l => l != "en"));
        Assert.Equal(24, headings.Count);
    }

    /// <summary>One space between words, and none at the end of a line.</summary>
    private static string Plain(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string NameOf(PdfInspector pdf, DictionaryToken area) => Text(pdf.Get(area, "Dest"));

    private static string Text(IToken token) => token is StringToken s ? s.Data : ((HexToken)token).Data;

    private static Dictionary<string, (int Page, double Y)> Places(PdfInspector pdf)
    {
        var kids = pdf.Get<ArrayToken>(pdf.Catalog, "Pages/Kids").Data.Select(k => ((IndirectReferenceToken)k).Data).ToList();
        var names = pdf.Get<ArrayToken>(pdf.Catalog, "Names/Dests/Names").Data;
        return Enumerable.Range(0, names.Count / 2).ToDictionary(i => Text(pdf.Resolve(names[2 * i])), i =>
        {
            var place = (ArrayToken)pdf.Resolve(names[2 * i + 1]);
            return (kids.IndexOf(((IndirectReferenceToken)place.Data[0]).Data) + 1, ((NumericToken)place.Data[3]).Double);
        });
    }
}
