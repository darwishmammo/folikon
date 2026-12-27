using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Folikon.Core.Files;
using Folikon.Core.Fonts;
using Folikon.Core.Objects;
using Folikon.Core.Text;

namespace Folikon.Core.Documents;

/// <summary>Glyphs that belong together, such as a letter and its accents.</summary>
/// <param name="Glyphs">The glyphs, whose numbers are also their codes in the PDF.</param>
/// <param name="ActualText">The text they stand for, or null if the font's Unicode map already says so.</param>
internal sealed record EncodedCluster(IReadOnlyList<ShapedGlyph> Glyphs, string? ActualText);

/// <summary>A font in a PDF. It collects the glyphs a document uses and is written when they are all known.</summary>
internal sealed class EmbeddedFont(FontFace face, PdfFileWriter writer)
{
    private const int MaxEntriesPerBlock = 100;
    private const string SoftHyphen = "\u00AD";

    /// <summary>The used glyphs and the text each one stands for.</summary>
    private readonly SortedDictionary<ushort, string> _texts = [];

    public PdfReference Reference { get; } = writer.Reserve();

    public IReadOnlyList<EncodedCluster> Encode(ShapedRun run)
    {
        // Damage is reported here and not at the end, when most of the document may already have been sent.
        foreach (var glyph in run.Glyphs)
            if (!_texts.ContainsKey(glyph.GlyphId)) face.CheckOutline(glyph.GlyphId);

        var clusters = new List<EncodedCluster>();
        for (var start = 0; start < run.Glyphs.Count;)
        {
            var end = start + 1;
            while (end < run.Glyphs.Count && run.Glyphs[end].Cluster == run.Glyphs[start].Cluster) end++;
            var textEnd = end < run.Glyphs.Count ? run.Glyphs[end].Cluster : run.Text.Length;
            var glyphs = run.Glyphs.Skip(start).Take(end - start).ToArray();
            clusters.Add(Encode(glyphs, StoredText(run.Text.AsSpan(run.Glyphs[start].Cluster..textEnd))));
            start = end;
        }
        return clusters;
    }

    public void Finish()
    {
        try { Write(); }
        catch (FontException e) { throw face.Name(e); }
    }

    private void Write()
    {
        var name = face.CanSubset ? $"{NamePrefix()}+{face.PostScriptName}" : face.PostScriptName;
        var isCff = face.Outlines == OutlineKind.Cff;
        var descriptor = new PdfDictionary
        {
            ["Type"] = new PdfName("FontDescriptor"),
            ["FontName"] = new PdfName(name),
            ["Flags"] = new PdfInteger(Flags()),
            ["FontBBox"] = new PdfArray(Scaled(face.Bounds.XMin), Scaled(face.Bounds.YMin), Scaled(face.Bounds.XMax), Scaled(face.Bounds.YMax)),
            ["ItalicAngle"] = new PdfReal(face.ItalicAngle),
            ["Ascent"] = Scaled(face.Ascender),
            ["Descent"] = Scaled(face.Descender),
            ["CapHeight"] = Scaled(face.CapHeight),
            // Fonts do not store the thickness of their stems. This is the usual estimate.
            ["StemV"] = new PdfInteger(50 + face.Weight * face.Weight / 4225),
            [isCff ? "FontFile3" : "FontFile2"] = isCff ? CffProgram() : TrueTypeProgram(),
        };
        var cidFont = new PdfDictionary
        {
            ["Type"] = new PdfName("Font"),
            ["Subtype"] = new PdfName(isCff ? "CIDFontType0" : "CIDFontType2"),
            ["BaseFont"] = new PdfName(name),
            ["CIDSystemInfo"] = new PdfDictionary
            {
                ["Registry"] = PdfString.FromText("Adobe"),
                ["Ordering"] = PdfString.FromText("Identity"),
                ["Supplement"] = new PdfInteger(0),
            },
            ["FontDescriptor"] = writer.Add(descriptor),
            ["W"] = Widths(),
        };
        if (!isCff) cidFont["CIDToGIDMap"] = new PdfName("Identity");

        writer.Write(Reference, new PdfDictionary
        {
            ["Type"] = new PdfName("Font"),
            ["Subtype"] = new PdfName("Type0"),
            ["BaseFont"] = new PdfName(isCff ? name + "-Identity-H" : name),
            ["Encoding"] = new PdfName("Identity-H"),
            ["DescendantFonts"] = new PdfArray(writer.Add(cidFont)),
            ["ToUnicode"] = writer.AddCompressed(new PdfDictionary(), UnicodeMap()),
        });
    }

    private EncodedCluster Encode(ShapedGlyph[] glyphs, string text)
    {
        if (glyphs is [var single])
        {
            _texts.TryAdd(single.GlyphId, text == SoftHyphen ? HyphenOf(single.GlyphId) : text);
            return new(glyphs, _texts[single.GlyphId] == text ? null : text);
        }
        // The cluster's real text is what counts, but each glyph still needs an entry in the map.
        var runes = text.EnumerateRunes().ToList();
        foreach (var glyph in glyphs)
        {
            var own = runes.Where(r => face.GetGlyph(r.Value) == glyph.GlyphId).Select(r => r.ToString()).FirstOrDefault();
            _texts.TryAdd(glyph.GlyphId, own ?? text);
        }
        return new(glyphs, text);
    }

    /// <summary>
    /// A hyphen that only shows because the line ends there. The map says that the glyph is an ordinary
    /// hyphen, since most programs apply the map to every hyphen in the document.
    /// </summary>
    private string HyphenOf(ushort glyph) => glyph == face.GetGlyph('\u2010') && glyph != face.GetGlyph('-') ? "\u2010" : "-";

    /// <summary>
    /// The text as it is stored in the file. Characters that are never shown, such as soft hyphens, are left
    /// out, unless there is a glyph for one, which is then the hyphen at the end of a line. Characters that mean nothing outside one font or program become the replacement character,
    /// because the standards forbid them.
    /// </summary>
    private static string StoredText(ReadOnlySpan<char> text)
    {
        var stored = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
            if (!ScriptClassifier.IsIgnorable(rune)) stored.Append((ScriptClassifier.HasPublicMeaning(rune) ? rune : Rune.ReplacementChar).ToString());
        return stored.Length > 0 ? stored.ToString() : text.Contains(SoftHyphen, StringComparison.Ordinal) ? SoftHyphen : Rune.ReplacementChar.ToString();
    }

    /// <summary>Six letters that differ for each selection of glyphs, as PDF requires for partial fonts.</summary>
    private string NamePrefix()
    {
        var glyphs = new byte[2 * _texts.Count];
        foreach (var (i, glyph) in _texts.Keys.Index()) BinaryPrimitives.WriteUInt16BigEndian(glyphs.AsSpan(2 * i), glyph);
        return string.Concat(SHA256.HashData(glyphs).Take(6).Select(b => (char)('A' + b % 26)));
    }

    private int Flags()
    {
        const int fixedPitch = 1, symbolic = 4, italic = 64;
        return symbolic | (face.IsFixedPitch ? fixedPitch : 0) | (face.ItalicAngle != 0 ? italic : 0);
    }

    private PdfReference TrueTypeProgram()
    {
        var program = face.CanSubset ? TrueTypeSubsetter.Subset(face, _texts.Keys.ToHashSet()) : TrueTypeSubsetter.WholeFont(face);
        return writer.AddCompressed(new PdfDictionary { ["Length1"] = new PdfInteger(program.Length) }, program);
    }

    private PdfReference CffProgram()
    {
        var glyphs = face.CanSubset ? _texts.Keys.ToHashSet() : Enumerable.Range(0, face.GlyphCount).Select(g => (ushort)g).ToHashSet();
        return writer.AddCompressed(new PdfDictionary { ["Subtype"] = new PdfName("CIDFontType0C") }, CffSubsetter.Subset(face, glyphs));
    }

    /// <summary>Widths as "first glyph [width width …]", with one list for each row of neighbouring glyphs.</summary>
    private PdfArray Widths()
    {
        var widths = new PdfArray();
        PdfArray? row = null;
        var previous = -2;
        foreach (var glyph in _texts.Keys)
        {
            if (glyph != previous + 1)
            {
                widths.Add(new PdfInteger(glyph));
                widths.Add(row = new PdfArray());
            }
            row!.Add(Scaled(face.GetAdvance(glyph)));
            previous = glyph;
        }
        return widths;
    }

    private byte[] UnicodeMap()
    {
        var map = new StringBuilder("""
            /CIDInit /ProcSet findresource begin
            12 dict begin
            begincmap
            /CIDSystemInfo <</Registry (Adobe) /Ordering (UCS) /Supplement 0>> def
            /CMapName /Adobe-Identity-UCS def
            /CMapType 2 def
            1 begincodespacerange
            <0000> <FFFF>
            endcodespacerange

            """.ReplaceLineEndings("\n"));
        foreach (var block in _texts.Chunk(MaxEntriesPerBlock))
        {
            map.Append(PdfInteger.Format(block.Length)).Append(" beginbfchar\n");
            foreach (var (glyph, text) in block)
                map.Append(CultureInfo.InvariantCulture, $"<{glyph:X4}> <{Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(text))}>\n");
            map.Append("endbfchar\n");
        }
        map.Append("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n");
        return Encoding.ASCII.GetBytes(map.ToString());
    }

    private PdfReal Scaled(int fontUnits) => new(fontUnits * 1000.0 / face.UnitsPerEm);
}
