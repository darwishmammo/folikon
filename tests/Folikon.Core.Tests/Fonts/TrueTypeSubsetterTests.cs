using System.Buffers.Binary;
using Folikon.Core.Fonts;
using Folikon.Core.Text;

namespace Folikon.Core.Tests.Fonts;

public class TrueTypeSubsetterTests
{
    internal const string Text = "Übergrößenträger € 1.234,50";

    private static readonly byte[] Original = TestFonts.NotoRegular;
    private static readonly SortedSet<ushort> Used = UsedGlyphs(DefaultFonts.Regular);
    private static readonly byte[] Subset = TrueTypeSubsetter.Subset(DefaultFonts.Regular, Used);

    [Fact]
    public void Keeps_used_glyphs_and_the_parts_they_are_built_from()
    {
        var kept = new HashSet<int>();
        void Keep(int glyph)
        {
            if (!kept.Add(glyph)) return;
            foreach (var part in Parts(Glyph(Original, glyph))) Keep(part);
        }
        Keep(0);
        foreach (var glyph in Used) Keep(glyph);
        Assert.True(kept.Count > Used.Count + 1, "The sample text should contain letters built from parts.");

        for (var glyph = 0; glyph < GlyphCount(Subset); glyph++)
        {
            var expected = kept.Contains(glyph) ? Glyph(Original, glyph) : [];
            // Glyphs may be padded to an even length.
            Assert.Equal(expected, Glyph(Subset, glyph)[..expected.Length]);
            Assert.InRange(Glyph(Subset, glyph).Length - expected.Length, 0, kept.Contains(glyph) ? 3 : 0);
        }
        Assert.Equal(kept.Max() + 1, GlyphCount(Subset));
    }

    [Fact]
    public void Keeps_the_widths_of_used_glyphs()
    {
        var hmtx = TestFonts.Table(Subset, "hmtx").Offset;
        foreach (var glyph in Used)
            Assert.Equal(DefaultFonts.Regular.GetAdvance(glyph), BinaryPrimitives.ReadUInt16BigEndian(Subset.AsSpan(hmtx + 4 * glyph)));
        Assert.Equal(4 * GlyphCount(Subset), TestFonts.Table(Subset, "hmtx").Length);
        Assert.Equal(GlyphCount(Subset), BinaryPrimitives.ReadUInt16BigEndian(Subset.AsSpan(TestFonts.Table(Subset, "hhea").Offset + 34)));
    }

    [Fact]
    public void Contains_only_the_tables_a_pdf_needs_with_correct_checksums()
    {
        Assert.Equal(["cvt ", "fpgm", "glyf", "head", "hhea", "hmtx", "loca", "maxp", "prep"], SfntFile.Parse(Subset).Tags.Order(StringComparer.Ordinal));
        Assert.True(Subset.Length < Original.Length / 10, $"{Subset.Length} bytes");

        for (var i = 0; i < BinaryPrimitives.ReadUInt16BigEndian(Subset.AsSpan(4)); i++)
        {
            var record = Subset.AsSpan(12 + i * 16, 16);
            var (offset, length) = (BinaryPrimitives.ReadInt32BigEndian(record[8..]), BinaryPrimitives.ReadInt32BigEndian(record[12..]));
            Assert.Equal(0, offset % 4);
            var table = Subset[offset..(offset + length)];
            if (record[..4].SequenceEqual("head"u8)) table.AsSpan(8, 4).Clear();
            Assert.Equal(BinaryPrimitives.ReadUInt32BigEndian(record[4..]), Sum(table));
        }
        Assert.Equal(0xB1B0AFBA, Sum(Subset));
    }

    [Fact]
    public void Gives_the_same_bytes_every_time() => Assert.Equal(Subset, TrueTypeSubsetter.Subset(FontFace.Load(TestFonts.NotoRegular), Used));

    [Fact]
    public void A_font_with_damaged_outlines_throws_a_FontException()
    {
        var damaged = TestFonts.NotoRegular;
        var (loca, length) = TestFonts.Table(damaged, "loca");
        damaged.AsSpan(loca, length).Fill(0xFF);

        Assert.Throws<FontException>(() => TrueTypeSubsetter.Subset(FontFace.Load(damaged), Used));
    }

    internal static SortedSet<ushort> UsedGlyphs(FontFace font) =>
        [.. new OpenTypeShaper().Shape(Text, font, "de", TextDirection.LeftToRight).Glyphs.Select(g => g.GlyphId)];

    private static int GlyphCount(byte[] font) => BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(TestFonts.Table(font, "maxp").Offset + 4));

    private static byte[] Glyph(byte[] font, int glyph)
    {
        var isLong = BinaryPrimitives.ReadInt16BigEndian(font.AsSpan(TestFonts.Table(font, "head").Offset + 50)) == 1;
        var (loca, glyf) = (TestFonts.Table(font, "loca").Offset, TestFonts.Table(font, "glyf").Offset);
        int At(int i) => isLong ? BinaryPrimitives.ReadInt32BigEndian(font.AsSpan(loca + 4 * i)) : 2 * BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(loca + 2 * i));
        return font[(glyf + At(glyph))..(glyf + At(glyph + 1))];
    }

    private static IEnumerable<int> Parts(byte[] glyph)
    {
        if (glyph.Length == 0 || BinaryPrimitives.ReadInt16BigEndian(glyph) >= 0) yield break;
        for (var at = 10; ;)
        {
            var flags = BinaryPrimitives.ReadUInt16BigEndian(glyph.AsSpan(at));
            yield return BinaryPrimitives.ReadUInt16BigEndian(glyph.AsSpan(at + 2));
            at += 4 + ((flags & 1) != 0 ? 4 : 2) + ((flags & 8) != 0 ? 2 : (flags & 0x40) != 0 ? 4 : (flags & 0x80) != 0 ? 8 : 0);
            if ((flags & 0x20) == 0) yield break;
        }
    }

    private static uint Sum(ReadOnlySpan<byte> data)
    {
        uint sum = 0;
        for (var i = 0; i < data.Length; i++) sum += (uint)data[i] << (24 - 8 * (i % 4));
        return sum;
    }
}
