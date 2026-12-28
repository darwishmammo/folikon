using Folikon.Core.Documents;
using Folikon.Core.Tests;
using Folikon.Layout.Blocks;
using Folikon.Layout.Text;
using static Folikon.Layout.Tests.LayoutTest;

namespace Folikon.Layout.Tests.Blocks;

public class ListTests
{
    private const double Line = 14, Spacing = 3;

    [Fact]
    public void Labels_are_right_aligned_before_the_text()
    {
        var list = List(("9.", Paragraph("Neun")), ("10.", Paragraph(string.Join(" ", Enumerable.Repeat("Zehn", 30)))));
        using var pdf = Draw(list, 200, 200);
        var lines = pdf.Pdf.GetPage(1).Letters.GroupBy(l => Math.Round(l.StartBaseLine.Y, 2)).OrderByDescending(g => g.Key).Select(g => g.ToList()).ToList();
        Assert.True(lines.Count >= 4);

        var dots = lines[..2].Select(l => l.Single(x => x.Value == ".")).ToList();
        Assert.Equal(dots[0].EndBaseLine.X, dots[1].EndBaseLine.X, 2);
        // The widest label starts at the very left, and half of the text size is free after the dots.
        Assert.Equal(0, lines[1][0].StartBaseLine.X, 2);
        Assert.Equal(["N", "Z", "Z", "Z"], [TextStart(lines[0]).Value, TextStart(lines[1]).Value, lines[2][0].Value, lines[3][0].Value]);
        Assert.All([TextStart(lines[0]), TextStart(lines[1]), lines[2][0], lines[3][0]], l => Assert.Equal(dots[0].EndBaseLine.X + 5, l.StartBaseLine.X, 2));

        // Narrow labels still leave one and a half times the text size.
        using var narrow = Draw(List(("•", Paragraph("Punkt"))), 200, 200);
        Assert.Equal(15, TextStart([.. narrow.Pdf.GetPage(1).Letters]).StartBaseLine.X, 2);

        static UglyToad.PdfPig.Content.Letter TextStart(List<UglyToad.PdfPig.Content.Letter> line) => line.First(l => l.Value is "N" or "Z" or "P");
    }

    [Fact]
    public void A_label_stands_on_the_first_line_of_its_text()
    {
        Block[] contents =
        [
            Paragraph("x", style: Style with { Size = 24 }), Paragraph("x", style: Style with { Size = 5 }), new StackBlock([new SpacerBlock(0), Paragraph("x")]),
            new BoxBlock(Paragraph("x"), new() { Padding = new(7), BorderWidth = 1 }), List(("x", Paragraph("x"))), new KeepTogetherBlock(Paragraph("x")),
        ];
        foreach (var content in contents)
        {
            using var pdf = Draw(List(("1.", content), ("2.", Paragraph("End"))), 200, 200);
            var letters = pdf.Pdf.GetPage(1).Letters;
            Assert.Equal(letters.First(l => l.Value == "1").StartBaseLine.Y, letters.First(l => l.Value == "x").StartBaseLine.Y, 2);
            Assert.All(letters, l => Assert.InRange(l.StartBaseLine.Y, 0, 200 - 5));
        }
        // Something without lines has its label at the top.
        Assert.Equal("a@15,0+30", FakeBlock.Drawn(List(("", new FakeBlock("a", 30))).Place(new(100, 50, true), Context()).Part));
    }

    [Fact]
    public void A_label_stays_with_its_first_line()
    {
        var list = List(("1.", Paragraph("a\nb\nc")), ("2.", Paragraph("d\ne\nf\ng")), ("3.", Paragraph("h")));

        // There would be room for one line of the second item, but a paragraph needs two.
        using var together = Draw(list, 200, 4 * Line + Spacing);
        Assert.Equal(["1.a", "b", "c"], Texts(together));
        Assert.Equal(["2.d", "e", "f", "g"], Texts(together, 2));

        list = List(("1.", Paragraph("a\nb\nc")), ("2.", Paragraph("d\ne\nf\ng")), ("3.", Paragraph("h")));
        using var divided = Draw(list, 200, 5 * Line + Spacing);
        Assert.Equal(["1.a", "b", "c", "2.d", "e"], Texts(divided));
        Assert.Equal(["f", "g", "3.h"], Texts(divided, 2));
        Assert.Equal(Start(divided, 1, "d"), Start(divided, 2, "f"), 2);

        static double Start(PdfInspector pdf, int page, string letter) => pdf.Pdf.GetPage(page).Letters.First(l => l.Value == letter).StartBaseLine.X;
    }

    [Fact]
    public void Items_without_text_show_their_label()
    {
        using var pdf = Draw(List(("1.", Paragraph("")), ("2.", Paragraph("b"))), 200, 2 * Line + Spacing);
        Assert.Equal(["1.", "2.b"], LinesOf(pdf));
        Assert.Equal(1, pdf.Pdf.NumberOfPages);
        // A label also needs room.
        using var next = Draw(new StackBlock([Paragraph("a"), List(("1.", Paragraph("")))]), 200, 2 * Line - 1);
        Assert.Equal(["1."], LinesOf(next, 2));
    }

    [Fact]
    public void An_empty_list_leaves_no_trace()
    {
        var before = new FakeBlock("a", 20) { SpaceAfter = 5 };
        Assert.Equal(["a@0+20 b@25+20"], FakeBlock.PagesOf(new StackBlock([before, List(), new FakeBlock("b", 20)]), 100));
    }

    [Fact]
    public void Lists_say_how_much_width_they_need()
    {
        var (list, text) = (List(("•", Paragraph("Donaudampfschiff fahrt"))).MeasureWidth(Context()), Paragraph("Donaudampfschiff fahrt").MeasureWidth(Context()));
        Assert.Equal((text.Least + 15, text.Comfortable + 15, text.Full + 15), (list.Least, list.Comfortable, list.Full));
        Assert.Contains("no room", Assert.Throws<DocumentException>(() => List(("•", Paragraph("a"))).Place(new(12, 100, true), Context())).Message);
    }

    private static IEnumerable<string> Texts(PdfInspector pdf, int page = 1) => LinesOf(pdf, page).Select(l => l.Trim());

    private static ListBlock List(params (string Label, Block Content)[] items) =>
        new([.. items.Select(i => new ListItem(i.Content, [new TextInline(i.Label, Style)]))], ListNumbering.Decimal, Style.Size, Spacing);
}
