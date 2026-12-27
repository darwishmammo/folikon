using System.Diagnostics;
using Folikon.Core.Fonts;

namespace Folikon.Core.Tests.Fonts;

public class FontFaceTests
{
    [Fact]
    public void Reads_a_cff_font()
    {
        var font = FontFace.Load(TestFonts.SourceSans);

        Assert.Equal(OutlineKind.Cff, font.Outlines);
        Assert.Equal(2478, font.GlyphCount);
        Assert.Equal("SourceSans3-Regular", font.PostScriptName);
        Assert.Equal(497, font.GetAdvance(font.GetGlyph('0')));
        Assert.True(font.CanSubset);
    }

    [Theory, InlineData(0x0000), InlineData(0x0004), InlineData(0x0008)]
    public void Loads_fonts_that_allow_embedding(int fsType) =>
        Assert.True(FontFace.Load(TestFonts.WithEmbeddingRights(TestFonts.NotoRegular, (ushort)fsType)).CanSubset);

    [Fact]
    public void Remembers_that_a_font_must_not_be_subset() =>
        Assert.False(FontFace.Load(TestFonts.WithEmbeddingRights(TestFonts.NotoRegular, 0x0100)).CanSubset);

    [Theory, InlineData(0x0002), InlineData(0x0200)]
    public void Refuses_fonts_that_forbid_embedding(int fsType)
    {
        var data = TestFonts.WithEmbeddingRights(TestFonts.NotoRegular, (ushort)fsType);

        var error = Assert.Throws<FontException>(() => FontFace.Load(data));
        Assert.Contains("'Noto Sans'", error.Message);
        Assert.Contains("embed", error.Message);
    }

    [Fact]
    public void Loads_each_font_of_a_collection()
    {
        var collection = TestFonts.Collection(TestFonts.NotoRegular, TestFonts.SourceSans);

        Assert.Equal("NotoSans-Regular", FontFace.Load(collection).PostScriptName);
        Assert.Equal("SourceSans3-Regular", FontFace.Load(collection, 1).PostScriptName);
        Assert.Contains("2 fonts", Assert.Throws<FontException>(() => FontFace.Load(collection, 2)).Message);
        Assert.Throws<FontException>(() => FontFace.Load(collection, -1));
        Assert.Throws<FontException>(() => FontFace.Load(TestFonts.NotoRegular, 1));
    }

    [Theory, InlineData("wOFF"), InlineData("wOF2")]
    public void Explains_that_web_fonts_must_be_converted(string signature)
    {
        var data = new byte[100];
        System.Text.Encoding.ASCII.GetBytes(signature).CopyTo(data, 0);

        Assert.Contains("Convert it to .ttf or .otf", Assert.Throws<FontException>(() => FontFace.Load(data)).Message);
    }

    [Fact]
    public void Refuses_files_that_are_not_fonts()
    {
        Assert.Throws<FontException>(() => FontFace.Load(Array.Empty<byte>()));
        Assert.Throws<FontException>(() => FontFace.Load("%PDF-1.7 this is not a font"u8.ToArray()));
    }

    [Fact]
    public void Damaged_fonts_load_or_throw_a_FontException_quickly()
    {
        var clock = Stopwatch.StartNew();
        foreach (var original in new[] { TestFonts.NotoRegular, TestFonts.SourceSans })
        {
            for (var i = 0; i < 100; i++) LoadAndUse(original[..(int)((long)original.Length * i / 100)]);

            var random = new Random(1);
            for (var i = 0; i < 500; i++)
            {
                var damaged = (byte[])original.Clone();
                // Half of the damage goes to the first kilobyte, where the table directory is.
                for (var n = 0; n < 20; n++) damaged[random.Next(n % 2 == 0 ? 1024 : damaged.Length)] = (byte)random.Next(256);
                LoadAndUse(damaged);
            }
        }
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), $"Took {clock.Elapsed}.");
    }

    private static void LoadAndUse(byte[] data)
    {
        try
        {
            var font = FontFace.Load(data);
            for (var c = 0; c < 0x500; c++) font.GetAdvance(font.GetGlyph(c));
            font.GetGlyph(0x1F600);
        }
        catch (FontException)
        {
        }
    }
}
