using Folikon.Layout.Columns;

namespace Folikon.Layout.Tests.Columns;

public class ColumnWidthsTests
{
    private static readonly WidthNeeds Small = new(10, 40, 100), Large = new(10, 60, 200), None = default;

    [Fact]
    public void Shares_divide_what_fixed_columns_leave() =>
        AssertWidths([100, 100, 300], 500, (new ColumnWidth.Fixed(100), None), (new ColumnWidth.Share(1), None), (new ColumnWidth.Share(3), None));

    [Theory, InlineData(600, 200, 400), InlineData(300, 100, 200), InlineData(200, 70, 130), InlineData(100, 40, 60), InlineData(60, 25, 35), InlineData(20, 10, 10)]
    public void Content_columns_get_more_the_more_they_lack(double available, double first, double second) =>
        AssertWidths([first, second], available, (new ColumnWidth.Content(), Small), (new ColumnWidth.Content(), Large));

    /// <summary>Shares take the rest, but never so little that their words break while others have room to spare.</summary>
    [Theory, InlineData(300, 100, 200), InlineData(160, 100, 60), InlineData(130, 49, 81)]
    public void Content_columns_come_before_shares(double available, double first, double second) =>
        AssertWidths([first, second], available, (new ColumnWidth.Content(), Small), (new ColumnWidth.Share(1), Large));

    /// <summary>Numbers stay narrow, so that they end close to the edge and not far from the text next to them.</summary>
    [Fact]
    public void Only_growing_columns_take_what_is_left_over()
    {
        AssertWidths([500, 100], 600, (new ColumnWidth.Content(), Large), (new ColumnWidth.Content(Grows: false), Small));
        AssertWidths([200, 400], 600, (new ColumnWidth.Content(Grows: false), Small), (new ColumnWidth.Content(Grows: false), Large));
    }

    [Fact]
    public void Columns_that_need_nothing_share_equally() =>
        AssertWidths([50, 50], 100, (new ColumnWidth.Content(), None), (new ColumnWidth.Content(), None));

    [Theory, InlineData(15, "20"), InlineData(-5, "20")]
    public void Too_little_room_is_an_error_with_both_sizes(double available, string needed)
    {
        var message = Assert.Throws<DocumentException>(() =>
            ColumnWidths.Solve([new ColumnWidth.Content(), new ColumnWidth.Content()], [Small, Large], available, "the table")).Message;

        Assert.Contains("the table", message);
        Assert.Contains($"{needed} points", message);
        Assert.Contains($"{Math.Max(0, available)} points", message);
        Assert.Throws<DocumentException>(() => ColumnWidths.Solve([new ColumnWidth.Fixed(100.1)], [None], 100, "the table"));
    }

    private static void AssertWidths(double[] expected, double available, params (ColumnWidth Width, WidthNeeds Needs)[] columns)
    {
        var widths = ColumnWidths.Solve([.. columns.Select(c => c.Width)], [.. columns.Select(c => c.Needs)], available, "the table");
        Assert.Equal(expected, widths.Select(w => Math.Round(w, 6)));
    }
}
