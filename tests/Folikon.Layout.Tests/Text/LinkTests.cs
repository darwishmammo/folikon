using Folikon.Core.Documents;
using Folikon.Core.Tests;
using Folikon.Layout.Blocks;
using Folikon.Layout.Columns;
using Folikon.Layout.Text;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Tokens;
using static Folikon.Layout.Tests.LayoutTest;

namespace Folikon.Layout.Tests.Text;

public class LinkTests
{
    private static readonly TextStyle Blue = Style with { Color = new(0, 0, 255), IsUnderlined = true };
    private static readonly InlineLink Web = new(new LinkTarget.Web("https://example.org/"), null);

    /// <summary>Review focus: a long link in a narrow cell, on several lines and two pages.</summary>
    [Fact]
    public void Each_line_of_a_link_can_be_clicked()
    {
        var address = string.Concat(Enumerable.Range(0, 200).Select(i => (char)('a' + i % 25)));
        var cell = new ParagraphBlock([new TextInline("See ", Style), new TextInline(address, Blue) { Link = Web }, new TextInline(" for more", Style)], HorizontalAlignment.Left);
        var table = new TableBlock([new ColumnWidth.Fixed(80)], [], new RowList([new([new(cell, Header: HeaderScope.Row)])]), [], new TableStyle());
        using var pdf = Draw(table, 100, 100);

        Assert.True(pdf.Pdf.NumberOfPages >= 2);
        var lines = 0;
        foreach (var page in pdf.Pdf.GetPages())
        {
            var expected = page.Letters.Where(l => IsBlue(l) && !string.IsNullOrWhiteSpace(l.Value)).GroupBy(l => Math.Round(l.StartBaseLine.Y, 2)).OrderByDescending(g => g.Key)
                .Select(g => (Left: g.Min(l => l.StartBaseLine.X), Right: g.Max(l => l.EndBaseLine.X), Bottom: g.Key - Style.Extent().Below, Top: g.Key + Style.Extent().Above)).ToList();
            lines += expected.Count;
            var actual = Areas(pdf, page.Number);
            Assert.Equal(expected.Count, actual.Count);
            foreach (var (e, a) in expected.Zip(actual)) Assert.All([(e.Left, a[0]), (e.Bottom, a[1]), (e.Right, a[2]), (e.Top, a[3])], p => Assert.Equal(p.Item1, p.Item2, 1.5e-2));
        }
        Assert.True(lines > 8);

        // All of them are one link, whose text and areas take turns.
        var paragraph = pdf.Get(pdf.Catalog, "StructTreeRoot/K/K/0/K/0/K/0/K/0/K/0");
        Assert.Equal("P", pdf.Name(paragraph, "S"));
        Assert.Equal(["Span", "Link", "Span"], ((ArrayToken)pdf.Get(paragraph, "K")).Data.Select(c => pdf.Name(c, "S")));
        Assert.Equal(lines, ((ArrayToken)pdf.Get(paragraph, "K/1/K")).Data.Count(c => pdf.Resolve(c) is DictionaryToken d && d.Data.ContainsKey("Obj")));
    }

    [Fact]
    public void Links_can_be_recognised_without_colour()
    {
        using var pdf = Draw(new ParagraphBlock([new TextInline("See ", Style), new TextInline("here", Blue with { Size = 20 }) { Link = Web }, new TextInline(".", Style)], HorizontalAlignment.Left), 200, 100);
        var letters = pdf.Pdf.GetPage(1).Letters.Where(IsBlue).ToList();
        var (x, y, width, height) = Assert.Single(Lines(pdf));
        // A line of 5 % of the size, a tenth of it below the text.
        Assert.Equal((letters[0].StartBaseLine.X, letters[^1].EndBaseLine.X - letters[0].StartBaseLine.X, 1), (x, width, height), new Near());
        Assert.Equal(letters[0].StartBaseLine.Y - 2, y + height, 0.02);
        // Screen readers do not know about it.
        Assert.Contains("/Artifact BMC", PdfInspector.Text(pdf.Get<StreamToken>(pdf.Catalog, "Pages/Kids/0/Contents")).Replace("/Artifact  BMC", "/Artifact BMC"));
    }

    [Fact]
    public void Neighbours_with_the_same_target_are_one_link()
    {
        var other = new InlineLink(new LinkTarget.Place("a"), null);
        using var pdf = Draw(new StackBlock([
            new ParagraphBlock([new TextInline("One ", Blue) { Link = Web }, new TextInline("link", Blue with { Bold = true }) { Link = Web with { } }, new TextInline(" two", Blue) { Link = other }], HorizontalAlignment.Left),
            new ParagraphBlock([new TextInline("Target", Style)], HorizontalAlignment.Left) { Anchor = new("a", "Target", 0) }]), 300, 100);

        Assert.Equal(2, Areas(pdf, 1).Count);
        Assert.Equal(["One link", "two"], Annotations(pdf, 1).Select(a => pdf.Get<StringToken>(a, "Contents").Data));
        Assert.Equal("a", pdf.Get<StringToken>(pdf.Catalog, "Pages/Kids/0/Annots/1/Dest").Data);
        Assert.Equal(100 - 14, ((NumericToken)pdf.Get(pdf.Catalog, "Names/Dests/Names/1/3")).Double, 0.01);
    }

    [Fact]
    public void A_link_can_contain_several_languages()
    {
        using var pdf = Draw(new ParagraphBlock([new TextInline("Zum ", Blue) { Link = Web }, new TextInline("Office", Blue with { Language = "en" }) { Link = Web }], HorizontalAlignment.Left), 300, 100);
        var link = pdf.Get(pdf.Catalog, "StructTreeRoot/K/K/0/K/0");
        Assert.Equal(("Link", "Span", "Span", "en"), (pdf.Name(link, "S"), pdf.Name(link, "K/0/S"), pdf.Name(link, "K/1/S"), pdf.Get<StringToken>(link, "K/1/Lang").Data));
        Assert.Equal("OBJR", pdf.Name(link, "K/2/Type"));
    }

    /// <summary>An area without text would be a trap for people who use the keyboard.</summary>
    [Fact]
    public void Links_without_visible_text_do_not_exist()
    {
        foreach (var text in new[] { "", " ", "\n", "\u200B", "\u00AD", null })
        {
            using var pdf = Draw(new ParagraphBlock([new TextInline("a", Style), new TextInline(text, Blue) { Link = Web }, new TextInline("b", Style)], HorizontalAlignment.Left), 300, 100);
            Assert.Empty(Areas(pdf, 1));
            Assert.Empty(Lines(pdf));
        }
        // Spaces at the end of a line, or lines without text inside a link, have no area either.
        using var broken = Draw(new ParagraphBlock([new TextInline("one \n \n two", Blue) { Link = Web }], HorizontalAlignment.Left), 300, 100);
        Assert.Equal(2, Areas(broken, 1).Count);
    }

    /// <summary>The header of a table comes again on the next page, but its link was already read.</summary>
    [Fact]
    public void Repeated_headers_have_their_link_and_anchor_once()
    {
        var header = new ParagraphBlock([new TextInline("Link", Blue) { Link = Web }], HorizontalAlignment.Left) { Anchor = new("top", "Link", 0) };
        var table = new TableBlock([new ColumnWidth.Share(1)], [new([new(header, Header: HeaderScope.Column)])], new RowList([.. Enumerable.Range(0, 20).Select(i => new TableRow([new(Paragraph($"{i}"))]))]), [], new TableStyle());
        using var pdf = Draw(table, 200, 100);
        Assert.True(pdf.Pdf.NumberOfPages > 2);
        Assert.Equal([1, 0], new[] { 1, 2 }.Select(p => Areas(pdf, p).Count));
        Assert.Equal(2, pdf.Get<ArrayToken>(pdf.Catalog, "Names/Dests/Names").Data.Count);
    }

    /// <summary>For numbers from PDF files, which are rounded.</summary>
    private sealed class Near : IEqualityComparer<(double, double, double)>
    {
        public bool Equals((double, double, double) a, (double, double, double) b) => Math.Abs(a.Item1 - b.Item1) < 0.02 && Math.Abs(a.Item2 - b.Item2) < 0.02 && Math.Abs(a.Item3 - b.Item3) < 0.02;
        public int GetHashCode((double, double, double) value) => 0;
    }

    private static bool IsBlue(Letter letter) => letter.Color.ToRGBValues() == (0, 0, 1);

    private static IReadOnlyList<IToken> Annotations(PdfInspector pdf, int page) =>
        ((DictionaryToken)pdf.Get(pdf.Catalog, $"Pages/Kids/{page - 1}")).Data.TryGetValue("Annots", out var annotations) ? ((ArrayToken)pdf.Resolve(annotations)).Data : [];

    private static List<double[]> Areas(PdfInspector pdf, int page) => [.. Annotations(pdf, page).Select(a => pdf.Get<ArrayToken>(a, "Rect").Data.Select(n => ((NumericToken)n).Double).ToArray())];

    /// <summary>All filled rectangles: left, bottom, width, height.</summary>
    private static List<(double X, double Y, double Width, double Height)> Lines(PdfInspector pdf) =>
        [.. pdf.Pdf.GetPage(1).Paths.Select(p => p.GetBoundingRectangle()!.Value).Select(r => (r.Left, r.Bottom, r.Width, r.Height))];
}
