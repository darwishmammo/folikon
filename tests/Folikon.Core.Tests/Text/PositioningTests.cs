using Folikon.Core.Fonts;
using Folikon.Core.Tests.Fonts;
using Folikon.Core.Text;

namespace Folikon.Core.Tests.Text;

public class PositioningTests
{
    private static readonly OpenTypeShaper Shaper = new();

    [Fact]
    public void Matches_HarfBuzz() => HarfBuzzOracle.AssertSame(HarfBuzzOracle.SampleTexts(), g => g);

    [Fact]
    public void Matches_HarfBuzz_on_random_text() => HarfBuzzOracle.AssertSame(HarfBuzzOracle.RandomTexts(), g => g);

    [Fact]
    public void Kerning_brings_AV_closer() => Assert.True(Width("AV") < Width("A") + Width("V"));

    [Fact]
    public void Digits_are_not_kerned()
    {
        foreach (var (_, face) in TestFonts.DefaultFaces)
            Assert.Equal(4 * face.GetAdvance(face.GetGlyph('0')), Width("1171", face));
    }

    [Fact]
    public void Accents_without_a_ready_made_letter_sit_on_their_letter_and_take_no_space()
    {
        // Lithuanian uses such letters in dictionaries; no single character exists for them.
        var glyphs = Shaper.Shape("m\u0303", DefaultFonts.Regular, "lt", TextDirection.LeftToRight).Glyphs;

        Assert.Equal(2, glyphs.Count);
        Assert.Equal(0, glyphs[1].AdvanceX);
        Assert.True(glyphs[1].OffsetX < 0);
        Assert.Equal(Width("m"), glyphs.Sum(g => g.AdvanceX));
    }

    [Fact]
    public void Invisible_characters_take_no_space()
    {
        Assert.Equal(Width("AV"), Width("A\u00ADV"));

        var accent = Shaper.Shape("m\u0303", DefaultFonts.Regular, "lt", TextDirection.LeftToRight).Glyphs[1];
        var separated = Shaper.Shape("m\u00AD\u0303", DefaultFonts.Regular, "lt", TextDirection.LeftToRight).Glyphs[1];
        Assert.Equal((accent.OffsetX, accent.OffsetY), (separated.OffsetX, separated.OffsetY));
    }

    private static int Width(string text, FontFace? face = null) =>
        Shaper.Shape(text, face ?? DefaultFonts.Regular, "en", TextDirection.LeftToRight).Glyphs.Sum(g => g.AdvanceX);
}
