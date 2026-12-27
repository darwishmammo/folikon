using Folikon.Core.Fonts;

namespace Folikon.Core.Tests.Fonts;

public class CffSubsetterTests
{
    private static readonly FontFace Font = FontFace.Load(TestFonts.SourceSans);
    private static readonly CffFile Original = CffFile.Parse(Font.File.Require("CFF "));
    private static readonly SortedSet<ushort> Used = TrueTypeSubsetterTests.UsedGlyphs(Font);
    private static readonly byte[] Bytes = CffSubsetter.Subset(Font, Used);
    private static readonly CffFile Subset = CffFile.Parse(new(Bytes));

    [Fact]
    public void Numbers_glyphs_by_id_so_that_the_pdf_can_refer_to_them_directly()
    {
        Assert.False(Original.IsCidKeyed);
        Assert.True(Subset.IsCidKeyed);
        Assert.Equal(Used.Max + 1, Subset.CharStrings.Count);
        for (var glyph = 0; glyph < Subset.CharStrings.Count; glyph++) Assert.Equal((int?)glyph, Subset.FindNamedGlyph(glyph));
    }

    [Fact]
    public void Keeps_used_glyphs_and_empties_the_rest()
    {
        for (var glyph = 0; glyph < Subset.CharStrings.Count; glyph++)
        {
            var expected = glyph == 0 || Used.Contains((ushort)glyph) ? Original.CharStrings[glyph].ToArray() : [0x0E];
            Assert.Equal(expected, Subset.CharStrings[glyph].ToArray());
        }
    }

    [Fact]
    public void Keeps_the_shared_drawing_instructions_and_font_settings()
    {
        Assert.Equal(Original.GlobalSubroutines.Count, Subset.GlobalSubroutines.Count);
        for (var i = 0; i < Original.GlobalSubroutines.Count; i++)
            Assert.Equal(Original.GlobalSubroutines[i].ToArray(), Subset.GlobalSubroutines[i].ToArray());

        var (before, after) = (Assert.Single(Original.FontDictionaries), Assert.Single(Subset.FontDictionaries));
        Assert.Equal(before.LocalSubroutines.Count, after.LocalSubroutines.Count);
        for (var i = 0; i < before.LocalSubroutines.Count; i++)
            Assert.Equal(before.LocalSubroutines[i].ToArray(), after.LocalSubroutines[i].ToArray());
        const int subroutines = 19;
        Assert.Equal(before.Private.Where(e => e.Operator != subroutines).Select(e => (e.Operator, Convert.ToHexString(e.Operands.Span))),
            after.Private.Where(e => e.Operator != subroutines).Select(e => (e.Operator, Convert.ToHexString(e.Operands.Span))));
        Assert.All(Enumerable.Range(0, Subset.CharStrings.Count), glyph => Assert.Equal(0, Subset.GetFontDictionary(glyph)));
    }

    [Fact]
    public void Is_much_smaller_and_the_same_every_time()
    {
        Assert.True(Bytes.Length < Font.File.Require("CFF ").Length * 4 / 10, $"{Bytes.Length} bytes");
        Assert.Equal(Bytes, CffSubsetter.Subset(FontFace.Load(TestFonts.SourceSans), Used));
    }

    [Fact]
    public void Can_subset_a_font_that_is_already_numbered()
    {
        var again = CffFile.Parse(new(CffSubsetter.Subset(new FontData(Bytes), new SortedSet<ushort> { Used.Min })));

        Assert.True(again.IsCidKeyed);
        Assert.Equal(Used.Min + 1, again.CharStrings.Count);
        Assert.Equal(Original.CharStrings[Used.Min].ToArray(), again.CharStrings[Used.Min].ToArray());
        Assert.Equal(Original.FontDictionaries[0].LocalSubroutines.Count, Assert.Single(again.FontDictionaries).LocalSubroutines.Count);
    }

    [Fact]
    public void Damaged_data_gives_a_result_or_a_FontException()
    {
        var data = Font.File.Require("CFF ").Memory.ToArray();
        for (var i = 0; i < 100; i++) Try(data[..(int)((long)data.Length * i / 100)]);
        var random = new Random(1);
        for (var i = 0; i < 300; i++)
        {
            var damaged = (byte[])data.Clone();
            for (var n = 0; n < 10; n++) damaged[random.Next(n % 2 == 0 ? 200 : damaged.Length)] = (byte)random.Next(256);
            Try(damaged);
        }

        static void Try(byte[] cff)
        {
            try { CffSubsetter.Subset(new FontData(cff), Used); }
            catch (FontException) { }
        }
    }
}
