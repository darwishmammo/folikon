namespace Folikon.Tests;

public class ValueTests
{
    [Fact]
    public void Lengths_convert_to_points()
    {
        Assert.All([25.4.Mm, 2.54.Cm, 1.Inch, 72.Pt, 72, 72.0], length => Assert.Equal(72, length.Points, 9));
        Length half = 1.Cm + 5.Mm - 10.Mm;
        Assert.Equal(5.Mm.Points, half.Points, 9);
        Assert.Equal(20.Mm.Points, (2 * 10.Mm).Points, 9);
    }

    [Theory, InlineData("#1F4E79", 0x1F, 0x4E, 0x79), InlineData("1f4e79", 0x1F, 0x4E, 0x79), InlineData("#fa0", 0xFF, 0xAA, 0x00)]
    public void Colours_can_be_written_as_on_the_web(string text, byte r, byte g, byte b) => Assert.Equal(new Color(r, g, b), Color.FromHex(text));

    [Theory, InlineData("red"), InlineData("#12345"), InlineData("#12345G"), InlineData("")]
    public void Other_colours_are_refused(string text) => Assert.Contains("#1F4E79", Assert.Throws<FormatException>(() => Color.FromHex(text)).Message);

    [Fact]
    public void Negative_spacing_is_refused() => Assert.Contains("negative", Assert.Throws<ArgumentOutOfRangeException>(() => new Theme { ParagraphSpacing = -1 }).Message);

    [Fact]
    public void Formats_work_without_a_document()
    {
        Assert.Equal("1.234,50\u00A0€", Formats.For("de-DE").Money(1234.5m, "EUR"));
        Assert.Contains("de-DE", Assert.Throws<DocumentException>(() => Formats.For("xx-YY")).Message);
        Assert.Equal([2, 0, 3, 2], new[] { "EUR", "JPY", "KWD", "HUF" }.Select(Formats.For("fr-FR").Decimals));
        Assert.Contains("EURO", Assert.Throws<DocumentException>(() => Formats.For("de-DE").Decimals("EURO")).Message);
    }

    [Fact]
    public void Page_sizes_can_be_turned()
    {
        Assert.Equal((595.28, 841.89), (PageSize.A4.Width.Points, PageSize.A4.Height.Points));
        Assert.Equal(PageSize.A4.Height, PageSize.A4.Landscape().Width);
        Assert.Equal(PageSize.A4.Landscape(), PageSize.A4.Landscape().Landscape());
    }
}
