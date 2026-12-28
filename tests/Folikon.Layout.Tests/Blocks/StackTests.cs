using Folikon.Layout.Blocks;
using static Folikon.Layout.Tests.FakeBlock;

namespace Folikon.Layout.Tests.Blocks;

public class StackTests
{
    [Fact]
    public void Blocks_stand_below_each_other_and_continue_on_the_next_page()
    {
        Assert.Equal(["a@0+20 b@20+30"], PagesOf(Stack(new FakeBlock("a", 20), new FakeBlock("b", 30)), 50));
        Assert.Equal(["a@0+20", "b@0+30"], PagesOf(Stack(new FakeBlock("a", 20), new FakeBlock("b", 30)), 49));
        Assert.Equal(["a@0+20 b@20+20", "b@0+40", "b@0+30 c@30+5"], PagesOf(Stack(new FakeBlock("a", 20), new FakeBlock("b", 90, step: 10), new FakeBlock("c", 5)), 40));
    }

    [Fact]
    public void Space_between_blocks_is_the_larger_of_both_and_disappears_at_the_top_of_a_page()
    {
        var stack = Stack(new FakeBlock("a", 20) { SpaceBefore = 7, SpaceAfter = 5 }, new FakeBlock("b", 20) { SpaceBefore = 8, SpaceAfter = 4 }, new FakeBlock("c", 20) { SpaceBefore = 3, SpaceAfter = 9 });

        Assert.Equal(["a@0+20 b@28+20 c@52+20"], PagesOf(stack, 72));
        Assert.Equal(["a@0+20 b@28+20", "c@0+20"], PagesOf(stack, 71));
        // To the outside, a stack has the space of its first and last block.
        Assert.Equal((7, 9), (stack.SpaceBefore, stack.SpaceAfter));
    }

    [Fact]
    public void Blocks_without_height_add_no_space()
    {
        var empty = LayoutTest.Paragraph("");
        Assert.Equal(["a@0+20 b@25+20"], PagesOf(Stack(new FakeBlock("a", 20) { SpaceAfter = 5 }, empty, empty, new FakeBlock("b", 20)), 100));
    }

    [Fact]
    public void A_heading_moves_to_the_next_page_with_its_text()
    {
        Block Heading(string name) => new FakeBlock(name, 20, staysWithNext: true);
        Block text = new FakeBlock("t", 50, step: 30);

        Assert.Equal(["a@0+10", "h@0+20 t@20+30", "t@0+20"], PagesOf(Stack(new FakeBlock("a", 10), Heading("h"), text), 59));
        Assert.Equal(["a@0+10 h@10+20 t@30+30", "t@0+20"], PagesOf(Stack(new FakeBlock("a", 10), Heading("h"), text), 60));
        Assert.Equal(["a@0+45", "h@0+20 i@20+20 t@40+30", "t@0+20"], PagesOf(Stack(new FakeBlock("a", 45), Heading("h"), Heading("i"), text), 80));
        // Alone on a page, headings stay: the next page would not be better.
        Assert.Equal(["h@0+20 i@20+20", "t@0+50"], PagesOf(Stack(Heading("h"), Heading("i"), new FakeBlock("t", 50)), 60));
        // Nothing follows this one.
        Assert.Equal(["a@0+30 h@30+20"], PagesOf(Stack(new FakeBlock("a", 30), Heading("h")), 60));
        // Space between a heading and its text does not separate them.
        Assert.Equal(["a@0+10", "h@0+20 t@25+50"], PagesOf(Stack(new FakeBlock("a", 10), Heading("h"), new SpacerBlock(5), new FakeBlock("t", 50)), 80));
    }

    [Fact]
    public void A_heading_does_not_stay_behind_with_a_line()
    {
        Block heading = new FakeBlock("h", 20, staysWithNext: true), line = new LineBlock(1, new(0, 0, 0));
        Assert.Equal(["a@0+10", "h@0+20 t@21+50"], PagesOf(Stack(new FakeBlock("a", 10), heading, line, new FakeBlock("t", 50)), 80));
        Assert.Equal(["a@0+10 h@10+20 t@31+49"], PagesOf(Stack(new FakeBlock("a", 10), heading, line, new FakeBlock("t", 49)), 80));
        // A line that follows other text does not hold it.
        Assert.Equal(["a@0+10 b@10+20", "t@0+50"], PagesOf(Stack(new FakeBlock("a", 10), new FakeBlock("b", 20), line, new FakeBlock("t", 50)), 80));
    }

    [Fact]
    public void Kept_together_blocks_move_as_one_unless_taller_than_a_page()
    {
        Block Together(double height) => new KeepTogetherBlock(Stack(new FakeBlock("b", 20) { SpaceBefore = 6 }, new FakeBlock("c", height, step: 10)));

        Assert.Equal(["a@0+20 b@26+20 c@46+10"], PagesOf(Stack(new FakeBlock("a", 20), Together(10)), 60));
        Assert.Equal(["a@0+20", "b@0+20 c@20+20"], PagesOf(Stack(new FakeBlock("a", 20), Together(20)), 60));
        Assert.Equal(["a@0+20", "b@0+20 c@20+40", "c@0+30"], PagesOf(Stack(new FakeBlock("a", 20), Together(70)), 60));
    }

    [Fact]
    public void A_page_break_ends_the_page_but_makes_no_empty_ones()
    {
        Block a = new FakeBlock("a", 20), b = new FakeBlock("b", 20), wall = new PageBreakBlock();

        Assert.Equal(["a@0+20", "b@0+20"], PagesOf(Stack(a, wall, b), 100));
        Assert.Equal(["a@0+20", "b@0+20"], PagesOf(Stack(wall, wall, a, wall, wall, b, wall, wall), 100));
        // The page is already full.
        Assert.Equal(["a@0+20", "b@0+20"], PagesOf(Stack(a, wall, b), 20));
    }

    [Fact]
    public void Extra_space_is_cut_off_at_the_end_of_a_page()
    {
        Assert.Equal(["a@0+20 b@50+20"], PagesOf(Stack(new FakeBlock("a", 20), new SpacerBlock(30), new FakeBlock("b", 20)), 100));
        Assert.Equal(["a@0+20", "b@0+20"], PagesOf(Stack(new FakeBlock("a", 20), new SpacerBlock(30), new FakeBlock("b", 20)), 45));
        Assert.Equal(["b@30+20"], PagesOf(Stack(new SpacerBlock(30), new FakeBlock("b", 20)), 100));
    }

    [Fact]
    public void A_line_that_is_thicker_than_a_page_is_an_error() =>
        Assert.Contains("no room for a line", Assert.Throws<DocumentException>(() => PagesOf(new StackBlock([new FakeBlock("x", 20), new LineBlock(60, new(0, 0, 0))]), 50)).Message);

    [Fact]
    public void A_nested_stack_behaves_like_its_blocks()
    {
        var nested = Stack(new FakeBlock("b", 20) { SpaceBefore = 6 }, new FakeBlock("c", 20, staysWithNext: true));

        Assert.Equal(["a@0+20 b@26+20 c@46+20 d@66+20"], PagesOf(Stack(new FakeBlock("a", 20), nested, new FakeBlock("d", 20)), 86));
        // Its last block is a heading, so all of it moves with the next block.
        Assert.Equal(["a@0+20", "b@0+20 c@20+20 d@40+20"], PagesOf(Stack(new FakeBlock("a", 20), nested, new FakeBlock("d", 20)), 70));
        Assert.Equal(new WidthNeeds(16, 40, 80), new StackBlock([new FakeBlock("a", 1), new FakeBlock("b", 1, width: 80)]).MeasureWidth(LayoutTest.Context()));
    }

    private static StackBlock Stack(params Block[] children) => new(children);
}
