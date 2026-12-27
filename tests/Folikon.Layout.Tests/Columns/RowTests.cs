using Folikon.Layout.Blocks;
using Folikon.Layout.Columns;
using UglyToad.PdfPig.Tokens;
using static Folikon.Layout.Tests.FakeBlock;

namespace Folikon.Layout.Tests.Columns;

public class RowTests
{
    private static readonly ColumnWidth Share = new ColumnWidth.Share(1);

    [Fact]
    public void Items_stand_side_by_side_with_a_gap()
    {
        var row = new RowBlock([new(new ColumnWidth.Fixed(20), new FakeBlock("a", 20)), new(Share, new FakeBlock("b", 30)), new(Share, new FakeBlock("c", 10))], gap: 10);

        Assert.Equal(["a@0+20 b@30,0+30 c@70,0+10 d@30+5"], PagesOf(new StackBlock([row, new FakeBlock("d", 5)]), 100));
        Assert.Equal(new WidthNeeds(20 + 10 + 10 + 20, 20 + 25 + 25 + 20, 20 + 50 + 50 + 20), row.MeasureWidth(LayoutTest.Context()));
    }

    [Fact]
    public void Items_continue_side_by_side_on_the_next_page()
    {
        var row = new RowBlock([new(Share, new FakeBlock("a", 100, step: 10)), new(Share, new FakeBlock("b", 30))], gap: 0);
        Assert.Equal(["a@0+60 b@50,0+30", "a@0+40"], PagesOf(row, 60));

        // An item that is done leaves its place empty, so the others do not move sideways.
        row = new RowBlock([new(Share, new FakeBlock("a", 30)), new(Share, new FakeBlock("b", 100, step: 10))], gap: 0);
        Assert.Equal(["a@0+30 b@50,0+60", "b@50,0+40"], PagesOf(row, 60));
    }

    [Fact]
    public void A_row_moves_to_the_next_page_if_one_item_cannot_start()
    {
        var row = new RowBlock([new(Share, new FakeBlock("a", 100, step: 10)), new(Share, new FakeBlock("b", 30))], gap: 0);
        Assert.Equal(["x@0+40", "a@0+60 b@50,0+30", "a@0+40"], PagesOf(new StackBlock([new FakeBlock("x", 40), row]), 60));
    }

    [Fact]
    public void Items_can_be_aligned_vertically()
    {
        string At(VerticalAlignment alignment) =>
            Assert.Single(PagesOf(new RowBlock([new(Share, new FakeBlock("a", 20), alignment), new(Share, new FakeBlock("b", 50))], 0), 100)).Split(' ')[0];

        Assert.Equal(["a@0+20", "a@15+20", "a@30+20"], [At(VerticalAlignment.Top), At(VerticalAlignment.Middle), At(VerticalAlignment.Bottom)]);
    }

    [Fact]
    public void Items_are_read_one_after_the_other()
    {
        Block Text(string name) => new StackBlock([.. Enumerable.Range(1, 6).Select(i => LayoutTest.Paragraph($"{name}{i}"))]);
        using var pdf = LayoutTest.Draw(new RowBlock([new(Share, Text("a")), new(Share, Text("b"))], 0), 200, 45);
        Assert.Equal(2, pdf.Pdf.NumberOfPages);

        var items = pdf.Get<ArrayToken>(pdf.Catalog, "StructTreeRoot/K/K").Data;
        Assert.Equal(["Div", "Div"], items.Select(i => pdf.Name(i, "S")));
        Assert.All(items, i => Assert.Equal(6, pdf.Get<ArrayToken>(i, "K").Data.Count));
    }
}
