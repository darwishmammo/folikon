using Folikon.Core.Fonts;
using Folikon.Tests.Shared;

namespace Folikon.Core.Tests.Fonts;

public class DefaultFontTests
{
    [Fact]
    public void Regular_has_the_expected_glyphs_and_metrics()
    {
        var font = DefaultFonts.Regular;

        Assert.Equal(OutlineKind.TrueType, font.Outlines);
        Assert.Equal(("Noto Sans", "NotoSans-Regular"), (font.FamilyName, font.PostScriptName));
        Assert.Equal((3884, 1000, 400), (font.GlyphCount, font.UnitsPerEm, font.Weight));
        Assert.Equal((36, 424, 350), (font.GetGlyph('A'), font.GetGlyph(0x410), font.GetGlyph(0x391)));
        Assert.Equal(0, font.GetGlyph(0x6F22));
        Assert.Equal((1069, -293, 0, 714), (font.Ascender, font.Descender, font.LineGap, font.CapHeight));
        Assert.Equal(0, font.ItalicAngle);
        Assert.False(font.IsFixedPitch);
    }

    [Fact]
    public void Faces_differ_in_weight_and_slant()
    {
        Assert.Equal((700, 0.0), (DefaultFonts.Bold.Weight, DefaultFonts.Bold.ItalicAngle));
        Assert.Equal((400, -12.0), (DefaultFonts.Italic.Weight, DefaultFonts.Italic.ItalicAngle));
        Assert.Equal((700, -12.0), (DefaultFonts.BoldItalic.Weight, DefaultFonts.BoldItalic.ItalicAngle));
    }

    [Fact]
    public void Every_face_has_all_letters_of_the_official_eu_languages()
    {
        foreach (var (name, face) in TestFonts.DefaultFaces)
        {
            var letters = string.Concat(EuText.Letters.Values) + string.Concat(EuText.Sentences.Values);
            var missing = (letters + letters.ToUpperInvariant()).Distinct().Where(c => face.GetGlyph(c) == 0);
            Assert.True(!missing.Any(), $"{name} lacks {string.Join(" ", missing.Select(c => $"{c} U+{(int)c:X4}"))}");
        }
    }

    [Fact]
    public void Digits_are_equally_wide_in_every_face()
    {
        foreach (var (_, face) in TestFonts.DefaultFaces)
        {
            var expected = face.ItalicAngle == 0 ? 572 : 551;
            Assert.All("0123456789", digit => Assert.Equal(expected, face.GetAdvance(face.GetGlyph(digit))));
        }
    }
}
