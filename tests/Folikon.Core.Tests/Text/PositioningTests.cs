using System.Buffers.Binary;
using Folikon.Core.Fonts;
using Folikon.Core.Tests.Fonts;
using Folikon.Core.Text;

namespace Folikon.Core.Tests.Text;

public class PositioningTests
{
    /// <summary>Some fonts contain a cut-off table, which HarfBuzz ignores. The font then works as if it had none.</summary>
    [Fact]
    public void A_font_with_a_broken_glyph_definition_table_still_works()
    {
        var original = TestFonts.NotoRegular;
        var (offset, length) = TestFonts.Table(original, "GDEF");
        var classes = BinaryPrimitives.ReadUInt16BigEndian(original.AsSpan(offset + 4));
        var withoutDefinitions = Shape([0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);

        Assert.Equal(withoutDefinitions, Shape([0, 1, 0]));
        Assert.Equal(withoutDefinitions, Shape(original[offset..(offset + classes + 10)]));
        Assert.NotEqual(0, length);

        IEnumerable<ShapedGlyph> Shape(byte[] definitions) => new OpenTypeShaper()
            .Shape("Affe e\u0301m\u0303 VA", FontFace.Load(TestFonts.WithTable(original, "GDEF", definitions)), "en", TextDirection.LeftToRight).Glyphs;
    }

    private static readonly OpenTypeShaper Shaper = new();

    [Fact]
    public void Matches_HarfBuzz() => HarfBuzzOracle.AssertSame(HarfBuzzOracle.SampleTexts(), g => g);

    [Fact]
    public void Matches_HarfBuzz_on_random_text() => HarfBuzzOracle.AssertSame(HarfBuzzOracle.RandomTexts(), g => g);

    [Fact]
    public void Kerning_brings_AV_closer() => Assert.True(Width("AV") < Width("A") + Width("V"));

    private static readonly byte[] OldKerning = TestFonts.KerningTable(DefaultFonts.Regular,
        [("AV", -80), ("VA", -80), ("To", -120), ("a ", 15)], [("AV", -7), ("Áa", 33)]);

    [Fact]
    public void Old_kerning_matches_HarfBuzz()
    {
        var font = TestFonts.WithTables(TestFonts.NotoRegular, ("GPOS", null), ("kern", OldKerning));
        var random = new Random(1);
        string[] texts = ["AVATAR To We", "A\u0301V", "A\u00ADV", "A\u200CV", "VAá", "A", "Ta To", "\u00ADAV\u00AD",
            .. Enumerable.Range(0, 500).Select(_ => string.Concat(Enumerable.Range(0, 8).Select(_ => "AVTo aÁ\u00AD"[random.Next(8)])))];

        HarfBuzzOracle.AssertSame(texts.Select(t => ("en", t)), g => g, [new HarfBuzzOracle("Noto Sans with old kerning", font)]);
        // Both lists count: 80 and 7.
        Assert.Equal(Width("A") + Width("V") - 87, Width("AV", FontFace.Load(font)));
    }

    [Fact]
    public void New_kerning_wins_if_a_font_has_both()
    {
        var both = FontFace.Load(TestFonts.WithTables(TestFonts.NotoRegular, ("kern", OldKerning)));

        Assert.Equal(Shaper.Shape("AVATAR To We", DefaultFonts.Regular, "en", TextDirection.LeftToRight).Glyphs,
            Shaper.Shape("AVATAR To We", both, "en", TextDirection.LeftToRight).Glyphs);
    }

    [Fact]
    public void Damaged_old_kerning_is_ignored_or_gives_a_FontException()
    {
        for (var length = 0; length < OldKerning.Length; length++)
        {
            try { Width("AVATAR To", FontFace.Load(TestFonts.WithTables(TestFonts.NotoRegular, ("GPOS", null), ("kern", OldKerning[..length])))); }
            catch (FontException) { }
        }
    }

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

        Assert.Equal(2, glyphs.Length);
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
