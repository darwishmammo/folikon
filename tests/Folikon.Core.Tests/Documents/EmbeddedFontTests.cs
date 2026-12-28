using System.Text;
using System.Text.RegularExpressions;
using Folikon.Core.Documents;
using Folikon.Core.Files;
using Folikon.Core.Fonts;
using Folikon.Core.Objects;
using Folikon.Core.Tests.Fonts;
using Folikon.Core.Text;
using UglyToad.PdfPig.Tokens;

namespace Folikon.Core.Tests.Documents;

public class EmbeddedFontTests
{
    [Fact]
    public void Embeds_truetype_fonts()
    {
        using var pdf = Embed(DefaultFonts.Regular, "Größe 12", out _);
        var font = pdf.Catalog.Data["TestFont"];

        Assert.Equal(("Font", "Type0", "Identity-H"), (pdf.Name(font, "Type"), pdf.Name(font, "Subtype"), pdf.Name(font, "Encoding")));
        Assert.Matches("^[A-Z]{6}\\+NotoSans-Regular$", pdf.Name(font, "BaseFont"));
        var cidFont = pdf.Get(font, "DescendantFonts/0");
        Assert.Equal(("CIDFontType2", "Identity"), (pdf.Name(cidFont, "Subtype"), pdf.Name(cidFont, "CIDToGIDMap")));
        Assert.Equal(("Adobe", "Identity"), (pdf.Get<StringToken>(cidFont, "CIDSystemInfo/Registry").Data, pdf.Get<StringToken>(cidFont, "CIDSystemInfo/Ordering").Data));
        Assert.Equal(pdf.Name(font, "BaseFont"), pdf.Name(cidFont, "FontDescriptor/FontName"));

        var program = PdfInspector.Content(pdf.Get<StreamToken>(cidFont, "FontDescriptor/FontFile2"));
        Assert.Equal(program.Length, pdf.Number(cidFont, "FontDescriptor/FontFile2/Length1"));
        Assert.Contains("glyf", SfntFile.Parse(program).Tags);
    }

    [Fact]
    public void Embeds_cff_fonts()
    {
        using var pdf = Embed(FontFace.Load(TestFonts.SourceSans), "Größe 12", out _);
        var cidFont = pdf.Get(pdf.Catalog.Data["TestFont"], "DescendantFonts/0");

        Assert.Equal("CIDFontType0", pdf.Name(cidFont, "Subtype"));
        Assert.Matches("^[A-Z]{6}\\+SourceSans3-Regular$", pdf.Name(cidFont, "BaseFont"));
        Assert.Equal(pdf.Name(cidFont, "BaseFont") + "-Identity-H", pdf.Name(pdf.Catalog.Data["TestFont"], "BaseFont"));
        Assert.False(((DictionaryToken)cidFont).Data.ContainsKey("CIDToGIDMap"));
        var program = pdf.Get<StreamToken>(cidFont, "FontDescriptor/FontFile3");
        Assert.Equal("CIDFontType0C", pdf.Name(program, "Subtype"));
        Assert.True(CffFile.Parse(new(PdfInspector.Content(program))).IsCidKeyed);
    }

    [Fact]
    public void Embeds_the_whole_font_if_its_licence_forbids_subsets()
    {
        var data = TestFonts.WithEmbeddingRights(TestFonts.NotoRegular, 0x0100);

        using var single = Embed(FontFace.Load(data), "a", out _);
        var cidFont = single.Get(single.Catalog.Data["TestFont"], "DescendantFonts/0");
        Assert.Equal("NotoSans-Regular", single.Name(cidFont, "BaseFont"));
        Assert.Equal(data, PdfInspector.Content(single.Get<StreamToken>(cidFont, "FontDescriptor/FontFile2")));

        // A collection cannot be embedded, so the font is taken out of it.
        using var collection = Embed(FontFace.Load(TestFonts.Collection(TestFonts.SourceSans, data), 1), "a", out _);
        var program = PdfInspector.Content(collection.Get<StreamToken>(collection.Catalog.Data["TestFont"], "DescendantFonts/0/FontDescriptor/FontFile2"));
        Assert.Equal(3884, FontFace.Load(program).GlyphCount);
        Assert.Equal(SfntFile.Parse(data).Tags.Order(StringComparer.Ordinal), SfntFile.Parse(program).Tags);

        var cff = TestFonts.WithEmbeddingRights(TestFonts.SourceSans, 0x0100);
        using var whole = Embed(FontFace.Load(cff), "a", out _);
        var outlines = CffFile.Parse(new(PdfInspector.Content(whole.Get<StreamToken>(whole.Catalog.Data["TestFont"], "DescendantFonts/0/FontDescriptor/FontFile3"))));
        Assert.Equal(2478, outlines.CharStrings.Count);
        Assert.True(outlines.CharStrings[2000].Length > 1);
    }

    [Fact]
    public void Describes_the_font_in_thousandths_of_its_size()
    {
        using var pdf = Embed(DefaultFonts.BoldItalic, "A", out _);
        var descriptor = pdf.Get(pdf.Catalog.Data["TestFont"], "DescendantFonts/0/FontDescriptor");

        Assert.Equal((1069, -293, 714, -12), (pdf.Number(descriptor, "Ascent"), pdf.Number(descriptor, "Descent"), pdf.Number(descriptor, "CapHeight"), pdf.Number(descriptor, "ItalicAngle")));
        const int symbolic = 4, italic = 64;
        Assert.Equal(symbolic | italic, pdf.Number(descriptor, "Flags"));
        Assert.True(pdf.Number(descriptor, "StemV") > 100);
    }

    [Fact]
    public void Lists_the_width_of_every_used_glyph()
    {
        using var pdf = Embed(DefaultFonts.Regular, "Affe VW", out var run);
        var widths = pdf.Get<ArrayToken>(pdf.Catalog.Data["TestFont"], "DescendantFonts/0/W").Data;

        var actual = new SortedDictionary<int, double>();
        for (var i = 0; i < widths.Count; i += 2)
        {
            var first = ((NumericToken)widths[i]).Int;
            foreach (var (offset, width) in ((ArrayToken)widths[i + 1]).Data.Index()) actual[first + offset] = ((NumericToken)width).Double;
        }
        Assert.Equal(run.Glyphs.Select(g => (int)g.GlyphId).Distinct().Order(), actual.Keys);
        Assert.All(actual, w => Assert.Equal(DefaultFonts.Regular.GetAdvance((ushort)w.Key), w.Value));
    }

    [Fact]
    public void Maps_glyphs_back_to_text()
    {
        using var pdf = Embed(DefaultFonts.Regular, "fi Ω\uFEFFé", out var run, out var clusters);
        var map = UnicodeMap(pdf);

        Assert.Equal("fi", map[run.Glyphs[0].GlyphId]);
        Assert.Equal(["fi", " ", "Ω", "é"], run.Glyphs.Select(g => map[g.GlyphId]));
        Assert.All(clusters, c => Assert.Null(c.ActualText));
        Assert.DoesNotContain(map.Values, v => v.Any(c => c is '\0' or '\uFEFF' or '\uFFFE'));
    }

    [Fact]
    public void Gives_the_real_text_where_the_map_cannot()
    {
        // This font shows a no-break space with the glyph of a normal space.
        var font = TestFonts.Without(TestFonts.NotoRegular, "\u00A0");
        using var pdf = Embed(font, "a b\u00A0c m\u0303", out var run, out var clusters);

        Assert.Equal([null, null, null, "\u00A0", null, null, "m\u0303"], clusters.Select(c => c.ActualText));
        Assert.Equal(2, clusters[^1].Glyphs.Count);
        var map = UnicodeMap(pdf);
        Assert.Equal(" ", map[run.Glyphs[1].GlyphId]);
        // Every glyph needs a map entry, also those that are covered by the real text.
        Assert.Equal(["m", "\u0303"], clusters[^1].Glyphs.Select(g => map[g.GlyphId]));
    }

    /// <summary>These characters mean nothing outside one font or program, and the standards forbid storing them as text.</summary>
    [Theory, InlineData("Icon \uE000 end", "Icon \uFFFD end"), InlineData("Bad \uFFFE end", "Bad \uFFFD end"), InlineData("Bad \uFDD0 end", "Bad \uFFFD end"),
        InlineData("Filler \u3164 end", "Filler \uFFFD end"), InlineData("\uE000 漢 \uE000", "\uFFFD 漢 \uFFFD"), InlineData("漢 \uE000", "漢 \uFFFD")]
    public void Characters_without_a_public_meaning_are_stored_as_the_replacement_character(string text, string stored)
    {
        var preparer = new TextPreparer(new OpenTypeShaper(), new(DefaultFonts.Regular), MissingCharacterPolicy.Substitute, _ => { });
        using var pdf = new PdfInspector(EmbedBytes(DefaultFonts.Regular, preparer.Prepare(text, "en"), out var clusters));

        var map = UnicodeMap(pdf);
        Assert.Equal(stored, string.Concat(clusters.Select(c => c.ActualText ?? map.GetValueOrDefault(Assert.Single(c.Glyphs).GlyphId))));
    }

    /// <summary>Text programs then join the two halves of a word again.</summary>
    [Fact]
    public void A_hyphen_at_a_line_break_is_stored_as_a_soft_hyphen()
    {
        var hyphen = DefaultFonts.Regular.GetGlyph('-');
        ShapedRun lineEnd = new(DefaultFonts.Regular, "\u00AD", [new(hyphen, 0, DefaultFonts.Regular.GetAdvance(hyphen), 0, 0)]);
        var ordinary = new OpenTypeShaper().Shape("a-", DefaultFonts.Regular, "en", TextDirection.LeftToRight);
        using var pdf = new PdfInspector(EmbedBytes(DefaultFonts.Regular, [lineEnd, ordinary], out var clusters));

        Assert.Equal(["\u00AD", null, null], clusters.Select(c => c.ActualText));
        // Programs that ignore the real text still find an ordinary hyphen everywhere.
        Assert.Equal("-", UnicodeMap(pdf)[hyphen]);
    }

    [Fact]
    public void Gives_the_same_bytes_every_time_and_a_new_name_for_other_glyphs()
    {
        Assert.Equal(EmbedBytes(DefaultFonts.Regular, "abc"), EmbedBytes(FontFace.Load(TestFonts.NotoRegular), "abc"));

        using var first = Embed(DefaultFonts.Regular, "abc", out _);
        using var second = Embed(DefaultFonts.Regular, "abcd", out _);
        Assert.NotEqual(first.Name(first.Catalog.Data["TestFont"], "BaseFont"), second.Name(second.Catalog.Data["TestFont"], "BaseFont"));
    }

    private static Dictionary<int, string> UnicodeMap(PdfInspector pdf)
    {
        var cmap = PdfInspector.Text(pdf.Get<StreamToken>(pdf.Catalog.Data["TestFont"], "ToUnicode"));
        return Regex.Matches(cmap, "<([0-9A-F]{4})> <((?:[0-9A-F]{4})+)>\n").Where(m => m.Groups[2].Value != "FFFF")
            .ToDictionary(m => Convert.ToInt32(m.Groups[1].Value, 16), m => Encoding.BigEndianUnicode.GetString(Convert.FromHexString(m.Groups[2].Value)));
    }

    /// <summary>Glyphs that belong together, and the text that the file says for them if the Unicode map does not.</summary>
    private sealed record EncodedCluster(IReadOnlyList<ShapedGlyph> Glyphs, string? ActualText);

    private static IEnumerable<EncodedCluster> Clusters(EmbeddedFont font, ShapedRun run)
    {
        font.Use(run);
        for (var start = 0; start < run.Glyphs.Length;)
        {
            var end = EmbeddedFont.EndOfCluster(run, start);
            yield return new([.. run.Glyphs.Skip(start).Take(end - start)], font.ActualTextOf(run, start, end));
            start = end;
        }
    }

    private static PdfInspector Embed(FontFace face, string text, out ShapedRun run) => Embed(face, text, out run, out _);

    private static PdfInspector Embed(FontFace face, string text, out ShapedRun run, out IReadOnlyList<EncodedCluster> clusters) =>
        new(EmbedBytes(face, text, out run, out clusters));

    private static byte[] EmbedBytes(FontFace face, string text) => EmbedBytes(face, text, out _, out _);

    private static byte[] EmbedBytes(FontFace face, string text, out ShapedRun run, out IReadOnlyList<EncodedCluster> clusters)
    {
        run = new OpenTypeShaper().Shape(text, face, "en", TextDirection.LeftToRight);
        return EmbedBytes(face, [run], out clusters);
    }

    private static byte[] EmbedBytes(FontFace face, IReadOnlyList<ShapedRun> runs, out IReadOnlyList<EncodedCluster> clusters)
    {
        var output = new PdfOutput();
        var writer = new PdfFileWriter(output);
        var pages = writer.Reserve();
        var page = writer.Add(new PdfDictionary { ["Type"] = new PdfName("Page"), ["Parent"] = pages, ["MediaBox"] = new PdfArray(new PdfInteger(0), new PdfInteger(0), new PdfInteger(9), new PdfInteger(9)) });
        writer.Write(pages, new PdfDictionary { ["Type"] = new PdfName("Pages"), ["Kids"] = new PdfArray(page), ["Count"] = new PdfInteger(1) });

        var font = new EmbeddedFont(face, writer);
        clusters = [.. runs.SelectMany(r => Clusters(font, r))];
        font.Finish();

        var catalog = writer.Add(new PdfDictionary { ["Type"] = new PdfName("Catalog"), ["Pages"] = pages, ["TestFont"] = font.Reference });
        writer.Finish(catalog, writer.Add(new PdfDictionary()));
        var stream = new MemoryStream();
        output.FlushTo(stream);
        return stream.ToArray();
    }
}
