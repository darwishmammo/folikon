using Folikon.Core.Tests;
using Folikon.Layout.Blocks;
using Folikon.Layout.Text;
using UglyToad.PdfPig.Tokens;
using static Folikon.Layout.Tests.FakeBlock;

namespace Folikon.Layout.Tests.Blocks;

public class BoxTests
{
    private static readonly BoxStyle Style = new() { Padding = new(1, 2, 3, 4), Background = new(255, 0, 0), BorderWidth = 5 };

    [Fact]
    public void Padding_and_border_surround_the_content()
    {
        Assert.Equal(["a@9,6+20 b@34+10"], PagesOf(new StackBlock([new BoxBlock(new FakeBlock("a", 20), Style), new FakeBlock("b", 10)]), 100));
        Assert.Equal(34, new BoxBlock(new FakeBlock("a", 20), Style).Place(new(100, 100, true), LayoutTest.Context()).Part!.Height);
        Assert.Equal(new WidthNeeds(26, 41, 66), new BoxBlock(new FakeBlock("a", 20), Style).MeasureWidth(LayoutTest.Context()));
    }

    [Fact]
    public void A_box_that_continues_has_a_complete_border_on_each_page()
    {
        var box = new BoxBlock(new FakeBlock("a", 50, step: 10), Style);
        Assert.Equal(["a@9,6+30", "a@9,6+20"], PagesOf(box, 44));
        // The next page is better if not even a small part fits.
        Assert.Equal(["b@0+21", "a@9,6+30", "a@9,6+20"], PagesOf(new StackBlock([new FakeBlock("b", 21), box]), 44));

        using var pdf = LayoutTest.Draw(new BoxBlock(LayoutTest.Paragraph("a\nb\nc\nd\ne"), Style), 100, 60);
        for (var page = 0; page < 2; page++)
        {
            var content = PdfInspector.Text(pdf.Get<StreamToken>(pdf.Catalog, $"Pages/Kids/{page}/Contents"));
            Assert.Equal(5, content.Split('\n').Count(l => l.EndsWith(" re", StringComparison.Ordinal)));
        }
    }

    /// <summary>A box without content still has its padding, which must not cover the footer.</summary>
    [Fact]
    public void A_box_without_content_moves_to_the_next_page_if_its_padding_does_not_fit()
    {
        Block Empty() => new BoxBlock(LayoutTest.Paragraph(null), new() { Padding = new(30), Background = new(255, 0, 0) });
        Assert.Null(Empty().Place(new(100, 59, IsFresh: false), LayoutTest.Context()).Part);
        Assert.Equal(60, Empty().Place(new(100, 60, IsFresh: false), LayoutTest.Context()).Part!.Height);
        Assert.Equal(["a@0+50", "b@60+10"], PagesOf(new StackBlock([new FakeBlock("a", 50), Empty(), new FakeBlock("b", 10)]), 100));
        Assert.Contains("60", Assert.Throws<DocumentException>(() => PagesOf(Empty(), 59)).Message);
    }

    [Fact]
    public void A_box_can_be_narrower_than_its_place()
    {
        string At(HorizontalAlignment alignment) => Assert.Single(PagesOf(new BoxBlock(new FakeBlock("a", 20), new() { Width = 40, Alignment = alignment }), 100));
        Assert.Equal(["a@0+20", "a@30,0+20", "a@60,0+20"], [At(HorizontalAlignment.Left), At(HorizontalAlignment.Center), At(HorizontalAlignment.Right)]);

        var message = Assert.Throws<DocumentException>(() => PagesOf(new BoxBlock(new FakeBlock("a", 20), new() { Width = 140.5 }), 100)).Message;
        Assert.Contains("140.5", message);
        Assert.Contains("100", message);
        Assert.Equal(new WidthNeeds(40, 40, 40), new BoxBlock(new FakeBlock("a", 20), new() { Width = 40 }).MeasureWidth(LayoutTest.Context()));
    }

    [Fact]
    public void Lines_take_their_thickness()
    {
        Assert.Equal(["a@0+20 b@22+20"], PagesOf(new StackBlock([new FakeBlock("a", 20), new LineBlock(2, default), new FakeBlock("b", 20)]), 100));
        using var pdf = LayoutTest.Draw(new LineBlock(2, default), 100, 60);
        Assert.Contains("0 58 100 2 re", PdfInspector.Text(pdf.Get<StreamToken>(pdf.Catalog, "Pages/Kids/0/Contents")));
    }
}
