using Folikon.Core.Fonts;
using Folikon.Core.Formatting;

namespace Folikon.Core.Tests.Formatting;

public class CultureFormatTests
{
    private static readonly DateOnly Date = new(2027, 1, 5);

    [Theory, InlineData("de-DE", -1234.5, "EUR", "-1.234,50\u00A0€"), InlineData("de-AT", -1234.5, "EUR", "-€\u00A01.234,50"), InlineData("de-CH", -1234.5, "CHF", "CHF-1'234.50"),
        InlineData("de-CH", 1234.5, "CHF", "CHF\u00A01'234.50"), InlineData("fr-FR", 1234.5, "EUR", "1\u202F234,50\u00A0€"), InlineData("sv-SE", -1234.5, "SEK", "\u22121\u00A0234,50\u00A0kr"),
        InlineData("nl-NL", -1234.5, "EUR", "€\u00A0-1.234,50"), InlineData("en-IE", 1234.5, "EUR", "€1,234.50"), InlineData("en-GB", 1234.5, "SEK", "SEK\u00A01,234.50"),
        InlineData("en-GB", -1234.5, "SEK", "-SEK\u00A01,234.50"), InlineData("da-DK", 1234.5, "DKK", "1.234,50\u00A0kr."), InlineData("es-ES", 1234.5, "EUR", "1.234,50\u00A0€"),
        InlineData("nb-NO", -1234567.891, "NOK", "\u22121\u00A0234\u00A0567,89\u00A0kr"), InlineData("de-DE", 999.5, "PLN", "999,50\u00A0PLN")]
    public void Money(string culture, double value, string currency, string expected) =>
        Assert.Equal(expected, CultureFormat.Get(culture).Money((decimal)value, currency));

    /// <summary>The decimals come from the currency standard. An amount is never rounded more than that.</summary>
    [Theory, InlineData("hu-HU", "HUF", "1\u00A0234,57\u00A0Ft"), InlineData("is-IS", "ISK", "1.235\u00A0kr."), InlineData("de-DE", "JPY", "1.235\u00A0¥"), InlineData("en-US", "KWD", "KWD\u00A01,234.567")]
    public void Money_has_the_decimals_of_its_currency(string culture, string currency, string expected) =>
        Assert.Equal(expected, CultureFormat.Get(culture).Money(1234.567m, currency));

    [Fact]
    public void Numbers_and_percentages()
    {
        var german = CultureFormat.Get("de-DE");
        Assert.Equal(["19\u00A0%", "5,5\u00A0%", "-19\u00A0%"], [german.Percent(0.19m), german.Percent(0.055m, 1), german.Percent(-0.19m)]);
        Assert.Equal(["0,00", "2,35", "-2,35", "3", "1.000"], [german.Number(-0.004m, 2), german.Number(2.345m, 2), german.Number(-2.345m, 2), german.Number(2.5m, 0), german.Number(999.5m, 0)]);
        Assert.Equal("79.228.162.514.264.337.593.543.950.335", german.Number(decimal.MaxValue, 0));
        Assert.Equal(("19%", "\u221219\u00A0%"), (CultureFormat.Get("en-IE").Percent(0.19m), CultureFormat.Get("sv-SE").Percent(-0.19m)));
        Assert.Equal(["-1234,50", "7"], [german.Plain(-1234.50m), german.Plain(7)]);
        // Without a number of decimals, nothing is hidden and nothing is added.
        Assert.Equal(["2,5", "10", "1.234,0001", "0", "-0,125"], [german.Number(2.50m), german.Number(10m), german.Number(1234.0001m), german.Number(0.000m), german.Number(-0.125m)]);
        Assert.Equal(["5,5\u00A0%", "19\u00A0%", "0,125\u00A0%"], [german.Percent(0.055m), german.Percent(0.19m), german.Percent(0.00125m)]);
        Assert.Equal(["0,0235\u00A0€", "2,0000\u00A0€"], [german.Money(0.0235m, "EUR", 4), german.Money(2m, "EUR", 4)]);
        Assert.Throws<ArgumentOutOfRangeException>(() => german.Number(1, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => german.Number(1, 29));
    }

    [Theory, InlineData("de-DE", "05.01.2027", "5. Januar 2027"), InlineData("fr-FR", "05/01/2027", "5 janvier 2027"), InlineData("sv-SE", "2027-01-05", "5 januari 2027"),
        InlineData("pl-PL", "5.01.2027", "5 stycznia 2027"), InlineData("hu-HU", "2027.\u00A001.\u00A005.", "2027. január 5."), InlineData("lv-LV", "05.01.2027", "2027. gada 5. janvāris"),
        InlineData("es-ES", "5/1/2027", "5 de enero de 2027"), InlineData("bg-BG", "5.01.2027\u202Fг.", "5 януари 2027\u202Fг."), InlineData("en-US", "1/5/2027", "January 5, 2027"),
        InlineData("nl-NL", "05-01-2027", "5 januari 2027"), InlineData("lt-LT", "2027-01-05", "2027 m. sausio 5 d.")]
    public void Dates(string culture, string shortDate, string longDate) =>
        Assert.Equal((shortDate, longDate), (CultureFormat.Get(culture).Date(Date), CultureFormat.Get(culture).LongDate(Date)));

    [Fact]
    public void Early_years_keep_four_digits() => Assert.Equal("01.02.0099", CultureFormat.Get("de-DE").Date(new(99, 2, 1)));

    [Fact]
    public void Finds_cultures_by_name_whatever_the_case()
    {
        Assert.Equal(("de-DE", "de"), (CultureFormat.Get("DE-de").Name, CultureFormat.Get("de-AT").Language));
        Assert.Equal(["de-DE", "en-GB", "fr-FR", "el-GR", "pt-PT", "nb-NO"], new[] { "de", "en", "fr", "el", "pt", "nb" }.Select(n => CultureFormat.Get(n).Name));
        Assert.Equal(39, CultureFormat.Supported.Count);

        var message = Assert.Throws<DocumentException>(() => CultureFormat.Get("xx-YY")).Message;
        Assert.Contains("'xx-YY'", message);
        Assert.Contains("de-AT, de-CH, de-DE", message);
    }

    [Theory, InlineData("EURO"), InlineData("eur"), InlineData("€"), InlineData("")]
    public void Refuses_what_is_not_a_currency_code(string currency) =>
        Assert.Contains("\"EUR\"", Assert.Throws<DocumentException>(() => CultureFormat.Get("de-DE").Money(1, currency)).Message);

    [Fact]
    public void Every_culture_can_format_everything_with_the_built_in_font()
    {
        foreach (var culture in CultureFormat.Supported.Select(CultureFormat.Get))
        {
            var texts = new List<string> { culture.Number(-1234.5m, 2), culture.Percent(-0.5m) };
            foreach (var currency in culture.KnownCurrencies.Append("XYZ")) texts.AddRange([culture.Money(1234.5m, currency), culture.Money(-1234.5m, currency)]);
            for (var month = 1; month <= 12; month++) texts.AddRange([culture.Date(new(2027, month, 28)), culture.LongDate(new(2027, month, 28))]);

            // Four countries write amounts in euros with the code instead of the sign.
            Assert.Equal(culture.Name is not ("de-CH" or "hu-HU" or "is-IS" or "ro-RO"), culture.KnownCurrencies.Contains("EUR"));
            Assert.All(texts, t => Assert.All(t, c => Assert.True(DefaultFonts.Regular.GetGlyph(c) != 0, $"{culture.Name}: '{c}' (U+{(int)c:X4}) in \"{t}\"")));
            Assert.All(texts.Skip(texts.Count - 24), t => Assert.Contains("2027", t));
        }
    }
}
