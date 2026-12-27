using Folikon.Core.Fonts;
using Folikon.Core.Tests.Fonts;
using Folikon.Core.Text;

namespace Folikon.Core.Tests.Text;

public class SubstitutionTests
{
    private static readonly OpenTypeShaper Shaper = new();

    [Fact]
    public void Matches_HarfBuzz() => HarfBuzzOracle.AssertSame(HarfBuzzOracle.SampleTexts(), g => (g.GlyphId, g.Cluster));

    [Fact]
    public void Matches_HarfBuzz_on_random_text() => HarfBuzzOracle.AssertSame(HarfBuzzOracle.RandomTexts(), g => (g.GlyphId, g.Cluster));

    [Theory, InlineData("e\u0301", "é"), InlineData("и\u0306", "й"), InlineData("U\u0308", "Ü"), InlineData("s\u0326", "ș"), InlineData("ι\u0308\u0301", "ΐ")]
    public void Accents_stored_separately_give_the_same_glyph(string separate, string combined)
    {
        var glyph = Assert.Single(Shape(separate));

        Assert.Equal(Assert.Single(Shape(combined)).GlyphId, glyph.GlyphId);
        Assert.NotEqual(0, glyph.GlyphId);
        Assert.Equal(0, glyph.Cluster);
    }

    [Fact]
    public void Letters_join_into_ligatures_unless_a_non_joiner_separates_them()
    {
        Assert.Single(Shape("fi"));

        var separated = Shape("f\u200Ci");
        Assert.Equal([Glyph('f'), Glyph('i')], separated.Select(g => g.GlyphId));
        Assert.Equal([0, 2], separated.Select(g => g.Cluster));
    }

    [Fact]
    public void Invisible_characters_give_no_glyph()
    {
        Assert.Equal([Glyph('a'), Glyph('b')], Shape("a\u00ADb").Select(g => g.GlyphId));
        Assert.Empty(Shape("\u00AD\u200B"));
        Assert.Empty(Shape(""));
    }

    [Fact]
    public void Text_order_from_right_to_left_is_not_supported_yet() =>
        Assert.Throws<NotSupportedException>(() => Shaper.Shape("a", DefaultFonts.Regular, "en", TextDirection.RightToLeft));

    [Fact]
    public void Scripts_are_recognised()
    {
        Assert.Equal((TextScript.Latin, TextScript.Greek, TextScript.Cyrillic, TextScript.Common), (Script("ß"), Script("ω"), Script("щ"), Script("€")));
        Assert.Equal((TextScript.Common, TextScript.Unsupported, TextScript.Unsupported), (Script("\u0301"), Script("漢"), Script("ع")));
        Assert.True(ScriptClassifier.IsIgnorable(new('\u00AD')));
        Assert.False(ScriptClassifier.IsIgnorable(new('a')));

        static TextScript Script(string text) => ScriptClassifier.Classify(System.Text.Rune.GetRuneAt(text, 0));
    }

    [Fact]
    public void Damaged_layout_tables_shape_or_throw_a_FontException()
    {
        var original = TestFonts.NotoRegular;
        var random = new Random(1);
        foreach (var table in new[] { "GSUB", "GPOS", "GDEF" })
        {
            var (offset, length) = TestFonts.Table(original, table);
            for (var i = 0; i < 150; i++)
            {
                var damaged = (byte[])original.Clone();
                for (var n = 0; n < 40; n++) damaged[offset + random.Next(n % 2 == 0 ? Math.Min(length, 600) : length)] = (byte)random.Next(256);
                try
                {
                    var face = FontFace.Load(damaged);
                    Shaper.Shape("Affine fi\u0301 VAT Ĳj\u0301", face, "nl", TextDirection.LeftToRight);
                    Shaper.Shape("Щи й ѝ", face, "bg", TextDirection.LeftToRight);
                }
                catch (FontException)
                {
                }
            }
        }
    }

    private static IReadOnlyList<ShapedGlyph> Shape(string text) =>
        Shaper.Shape(text, DefaultFonts.Regular, "en", TextDirection.LeftToRight).Glyphs;

    private static ushort Glyph(char c) => DefaultFonts.Regular.GetGlyph(c);
}
