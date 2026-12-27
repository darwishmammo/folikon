using Folikon.Core.Documents;
using Folikon.Core.Fonts;
using Folikon.Tests.Shared;

namespace Folikon.Core.Tests.Documents;

public class HeadingOrderTests
{
    private readonly DocumentWriter _document = new(new MemoryStream(), SampleDocuments.Properties("Headings", "en"));
    private readonly PageCanvas _page;

    public HeadingOrderTests() => _page = _document.BeginPage(200, 100);

    [Theory, InlineData("1"), InlineData("111"), InlineData("12312"), InlineData("1234561")]
    public void Headings_may_go_down_one_level_at_a_time_and_up_any_number(string levels)
    {
        foreach (var level in levels) Draw(Add(_document.Root, level - '0'));

        _document.Finish();
    }

    [Theory, InlineData("2", "must have level 1, but this one has level 2"), InlineData("13", "level 3 cannot follow a heading of level 1"),
        InlineData("12314", "level 4 cannot follow a heading of level 1")]
    public void A_skipped_level_is_refused_where_it_is_added(string levels, string problem)
    {
        foreach (var level in levels[..^1]) Draw(Add(_document.Root, level - '0'));

        var error = Assert.Throws<DocumentException>(() => Add(_document.Root, levels[^1] - '0'));

        Assert.Contains(problem, error.Message);
        // The refused heading leaves nothing behind.
        if (levels.Length > 1) _document.Finish();
    }

    [Fact]
    public void Headings_without_text_do_not_count_because_they_are_left_out_of_the_file()
    {
        Add(_document.Root, 1);
        Draw(Add(_document.Root, 2));

        Assert.Contains("must have level 1", Assert.Throws<DocumentException>(_document.Finish).Message);
    }

    [Fact]
    public void Reading_order_counts_even_if_headings_were_added_in_another_order()
    {
        var first = _document.Root.AddChild(StructureType.Paragraph);
        Draw(Add(_document.Root, 1));
        Draw(Add(first, 2));

        Assert.Contains("must have level 1", Assert.Throws<DocumentException>(_document.Finish).Message);
    }

    private static StructureElement Add(StructureElement parent, int level) => parent.AddChild(StructureType.Heading1 + level - 1);

    private void Draw(StructureElement element) =>
        _page.DrawText(element, 10, 20, 12, new(0, 0, 0), Assert.Single(SampleDocuments.Shape(DefaultFonts.Regular, "Text", "en")));
}
