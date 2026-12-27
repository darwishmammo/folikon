using Folikon.Core.Fonts;
using Folikon.Core.Tests.Fonts;
using Folikon.Core.Text;

namespace Folikon.Core.Tests.Text;

public class TextPreparerTests
{
    private readonly List<Diagnostic> _reported = [];

    [Fact]
    public void Names_the_font_character_and_place_when_a_glyph_is_missing()
    {
        var error = Assert.Throws<MissingCharacterException>(() => Prepare("Kunde 😀!"));

        Assert.Equal("The font 'Noto Sans' has no glyph for '😀' (U+1F600) at position 6 in \"Kunde 😀!\". Add a fallback font that contains it.", error.Message);
    }

    [Theory, InlineData("Kunde 漢字", "'漢' (U+6F22) at position 6"), InlineData("عميل", "'ع' (U+0639) at position 0")]
    public void Explains_that_a_script_is_not_supported_whatever_the_font(string text, string where)
    {
        var error = Assert.Throws<MissingCharacterException>(() => Prepare(text));

        Assert.Contains(where, error.Message);
        Assert.Contains("not supported in this version", error.Message);
        Assert.DoesNotContain("fallback", error.Message);
    }

    [Fact]
    public void Can_show_a_substitute_instead_and_reports_each_character_once()
    {
        var runs = Prepare("Kunde 漢字漢", MissingCharacterPolicy.Substitute);

        Assert.Equal(["Kunde ", "漢字漢"], runs.Select(r => r.Text));
        var symbol = DefaultFonts.Regular.GetGlyph(0xFFFD);
        Assert.Equal([(symbol, 0), (symbol, 1), (symbol, 2)], runs[1].Glyphs.Select(g => (g.GlyphId, g.Cluster)));
        Assert.All(runs[1].Glyphs, g => Assert.Equal(DefaultFonts.Regular.GetAdvance(symbol), g.AdvanceX));
        Assert.Equal(["FOL001", "FOL001"], _reported.Select(d => d.Code));
        Assert.Contains("'漢' (U+6F22)", _reported[0].Message);
    }

    [Fact]
    public void Stops_if_no_font_has_a_replacement_symbol()
    {
        var fonts = new FontSet(TestFonts.Without(TestFonts.NotoRegular, "\uFFFD?"));

        Assert.Contains("replacement symbol", Assert.Throws<MissingCharacterException>(() => Prepare("漢", MissingCharacterPolicy.Substitute, fonts)).Message);
    }

    [Fact]
    public void Uses_a_fallback_font_only_for_what_the_first_font_lacks()
    {
        var primary = TestFonts.Without(TestFonts.NotoRegular, "№\u0303");

        var runs = Prepare("Rechnung № 5", fonts: new(primary, DefaultFonts.Bold));
        Assert.Equal([("Rechnung ", primary), ("№", DefaultFonts.Bold), (" 5", primary)], runs.Select(r => (r.Text, r.Font)));

        // The accent is missing, so its letter moves to the fallback font with it.
        runs = Prepare("am\u0303b", fonts: new(primary, DefaultFonts.Bold));
        Assert.Equal([("a", primary), ("m\u0303", DefaultFonts.Bold), ("b", primary)], runs.Select(r => (r.Text, r.Font)));
    }

    [Fact]
    public void Splits_text_where_the_script_changes_but_keeps_shared_characters_with_their_neighbours() =>
        Assert.Equal(["\"12\" Größe, ", "Щука 5, ", "αβγ!"], Prepare("\"12\" Größe, Щука 5, αβγ!").Select(r => r.Text));

    [Fact]
    public void Works_with_fonts_that_lack_special_spaces_and_hyphens()
    {
        var font = TestFonts.Without(TestFonts.NotoRegular, "\u00A0\u202F\u2010\u2011");

        var glyphs = Assert.Single(Prepare("1\u00A02\u202F3\u20114", fonts: new(font))).Glyphs;

        var space = font.GetGlyph(' ');
        Assert.Equal([font.GetGlyph('1'), space, font.GetGlyph('2'), space, font.GetGlyph('3'), font.GetGlyph('-'), font.GetGlyph('4')], glyphs.Select(g => g.GlyphId));
        Assert.Equal((font.GetAdvance(space), font.GetAdvance(space) / 2), (glyphs[1].AdvanceX, glyphs[3].AdvanceX));

        var withHyphen = TestFonts.Without(TestFonts.NotoRegular, "\u2011");
        Assert.Equal(withHyphen.GetGlyph(0x2010), Assert.Single(Assert.Single(Prepare("\u2011", fonts: new(withHyphen))).Glyphs).GlyphId);
    }

    [Theory, InlineData("a\tb", "tab", 1), InlineData("ab\nc", "line break", 2), InlineData("ab\r\n", "line break", 2), InlineData("\u2028", "line break", 0),
        InlineData("ab\u0001", "U+0001", 2)]
    public void Refuses_characters_that_cannot_be_drawn(string text, string what, int position) => AssertRefused(text, what, position);

    [Fact]
    public void Refuses_half_of_a_two_part_character()
    {
        // Not possible as test data in attributes, because .NET stores those as UTF-8.
        AssertRefused("a" + "😀"[0], "U+D83D", 1);
        AssertRefused("😀"[1] + "a", "U+DE00", 0);
    }

    private void AssertRefused(string text, string what, int position)
    {
        var error = Assert.Throws<DocumentException>(() => Prepare(text));

        Assert.Contains(what, error.Message);
        Assert.Contains($"position {position}", error.Message);
    }

    [Fact]
    public void Quotes_only_a_short_part_of_long_texts()
    {
        var text = new string('a', 500) + "😀" + new string('b', 500);

        var message = Assert.Throws<MissingCharacterException>(() => Prepare(text)).Message;

        var quote = message[(message.IndexOf('"') + 1)..message.LastIndexOf('"')];
        Assert.Contains("position 500", message);
        Assert.Contains("a😀b", quote, StringComparison.Ordinal);
        Assert.StartsWith("…a", quote, StringComparison.Ordinal);
        Assert.EndsWith("b…", quote, StringComparison.Ordinal);
        Assert.InRange(quote.Trim('…').Length, 30, 40);
    }

    [Fact]
    public void Empty_text_gives_nothing() => Assert.Empty(Prepare(""));

    private IReadOnlyList<ShapedRun> Prepare(string text, MissingCharacterPolicy policy = MissingCharacterPolicy.Fail, FontSet? fonts = null) =>
        new TextPreparer(new OpenTypeShaper(), fonts ?? new(DefaultFonts.Regular), policy, _reported.Add).Prepare(text, "de");
}
