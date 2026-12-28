using System.Text;
using Folikon.Core.Fonts.Layout;

namespace Folikon.Core.Fonts;

internal enum OutlineKind { TrueType, Cff }

/// <summary>One font: its names, metrics, character map and tables. Never changes after loading, so threads can share it.</summary>
internal sealed class FontFace
{
    private const uint HeadMagic = 0x5F0F3CF5;
    private const int MaxNameSize = 512; // bytes; real names are much shorter

    private readonly CharacterMap _characters;
    private readonly FontData _advances;
    private readonly int _advanceCount;
    private readonly Lazy<FontLayout> _layout;
    private readonly Lazy<CffFile> _cff;

    private FontFace(SfntFile file)
    {
        File = file;
        (FamilyName, PostScriptName) = ReadNames(file);

        if (file.TryGetData("CFF2", out _))
            throw new FontException($"The font '{FamilyName}' is a variable font in CFF2 format, which PDF cannot embed. Use a static .otf or .ttf version of it.");
        Outlines = file.TryGetData("CFF ", out _) ? OutlineKind.Cff : OutlineKind.TrueType;

        var head = file.Require("head");
        if (head.U32(12) != HeadMagic) throw FontData.Damaged();
        UnitsPerEm = head.U16(18);
        if (UnitsPerEm is < 16 or > 16384) throw FontData.Damaged();
        Bounds = (head.I16(36), head.I16(38), head.I16(40), head.I16(42));

        GlyphCount = file.Require("maxp").U16(4);
        if (GlyphCount == 0) throw FontData.Damaged();
        if (Outlines == OutlineKind.TrueType)
        {
            file.Require("glyf");
            file.Require("loca").Bytes(0, (GlyphCount + 1) * (head.I16(50) == 0 ? 2 : 4));
        }

        var hhea = file.Require("hhea");
        (Ascender, Descender, LineGap) = (hhea.I16(4), hhea.I16(6), hhea.I16(8));
        _advanceCount = hhea.U16(34);
        _advances = file.Require("hmtx");
        if (_advanceCount == 0) throw FontData.Damaged();
        _advances.Bytes(0, _advanceCount * 4);

        (Weight, CapHeight, XHeight, CanSubset) = (400, UnitsPerEm * 7 / 10, UnitsPerEm / 2, true);
        if (file.TryGetData("OS/2", out var os2))
        {
            Weight = os2.U16(4);
            CanSubset = CheckEmbeddingRights(os2.U16(8));
            var usesTypographicMetrics = (os2.U16(62) & 0x80) != 0;
            if (usesTypographicMetrics) (Ascender, Descender, LineGap) = (os2.I16(68), os2.I16(70), os2.I16(72));
            if (os2.U16(0) >= 2 && os2.I16(88) > 0) CapHeight = os2.I16(88);
            if (os2.U16(0) >= 2 && os2.I16(86) > 0) XHeight = os2.I16(86);
        }
        if (file.TryGetData("post", out var post))
        {
            ItalicAngle = (int)post.U32(4) / 65536.0;
            IsFixedPitch = post.U32(12) != 0;
        }
        _characters = CharacterMap.Load(file.Require("cmap"));
        _layout = new(() => new FontLayout(this));
        _cff = new(() => CffFile.Parse(file.Require("CFF ")), LazyThreadSafetyMode.PublicationOnly);
    }

    public SfntFile File { get; }
    public OutlineKind Outlines { get; }

    /// <summary>False if the font's licence settings require embedding it whole.</summary>
    public bool CanSubset { get; }

    public string FamilyName { get; }
    public string PostScriptName { get; }
    public int UnitsPerEm { get; }
    public int GlyphCount { get; }
    public int Ascender { get; }
    public int Descender { get; }
    public int LineGap { get; }
    public int CapHeight { get; }

    /// <summary>The height of small letters such as x.</summary>
    public int XHeight { get; }

    public int Weight { get; }
    public double ItalicAngle { get; }
    public bool IsFixedPitch { get; }
    public (int XMin, int YMin, int XMax, int YMax) Bounds { get; }

    /// <summary>The font's rules for ligatures, accents and kerning.</summary>
    public FontLayout Layout => _layout.Value;

    /// <summary>The outlines of a font of the kind <see cref="OutlineKind.Cff"/>.</summary>
    public CffFile Cff => _cff.Value;

    /// <summary>Throws a <see cref="FontException"/> if the glyph cannot be put into a PDF.</summary>
    public void CheckOutline(ushort glyph)
    {
        try
        {
            if (Outlines == OutlineKind.TrueType) TrueTypeSubsetter.CheckOutline(this, glyph);
            else CffSubsetter.CheckOutline(Cff, glyph);
        }
        catch (FontException e) { throw Name(e); }
    }

    /// <summary>Adds the name of this font to an error, if it does not mention it yet.</summary>
    public FontException Name(FontException error) => error.Message.Contains($"'{FamilyName}'", StringComparison.Ordinal)
        ? error
        : new FontException($"The font '{FamilyName}' cannot be used. {error.Message}", error);

    /// <summary>Reads a .ttf, .otf or .ttc file. Variable TrueType fonts use their default instance.</summary>
    public static FontFace Load(ReadOnlyMemory<byte> data, int collectionIndex = 0) => new(SfntFile.Parse(data, collectionIndex));

    /// <summary>The glyph for a code point, or 0 if the font does not have it.</summary>
    public ushort GetGlyph(int codePoint)
    {
        var glyph = _characters.Find(codePoint);
        return glyph < GlyphCount ? (ushort)glyph : (ushort)0;
    }

    /// <summary>The glyph's width in font units.</summary>
    public int GetAdvance(ushort glyph) => _advances.U16(4 * Math.Min((int)glyph, _advanceCount - 1));

    private bool CheckEmbeddingRights(ushort fsType)
    {
        const int kindMask = 0x000F, restricted = 0x0002, noSubsetting = 0x0100, bitmapsOnly = 0x0200;
        if ((fsType & kindMask) == restricted || (fsType & bitmapsOnly) != 0)
            throw new FontException($"The licence settings of the font '{FamilyName}' do not allow a document to embed it. Folikon must embed every font, so use another font or a version that allows embedding.");
        return (fsType & noSubsetting) == 0;
    }

    private static (string Family, string PostScript) ReadNames(SfntFile file)
    {
        string? family = null, postScript = null;
        if (file.TryGetData("name", out var names))
        {
            int familyRecord = 0, postScriptRecord = 0, count = names.U16(2);
            for (var i = 0; i < count; i++)
            {
                var record = 6 + i * 12;
                var id = names.U16(record + 6);
                // Prefer the US English Windows name; otherwise keep the first one found.
                var isPreferred = names.U16(record) == 3 && names.U16(record + 4) == 0x409;
                if (id == 1 && (familyRecord == 0 || isPreferred)) familyRecord = record;
                if (id == 6 && (postScriptRecord == 0 || isPreferred)) postScriptRecord = record;
            }
            (family, postScript) = (ReadName(names, familyRecord), ReadName(names, postScriptRecord));
        }
        family = string.IsNullOrWhiteSpace(family) ? "Unnamed" : family;
        postScript = string.Concat((postScript ?? family).Where(c => c is > ' ' and < (char)127 && !"()<>[]{}/%#".Contains(c)));
        return (family, postScript.Length == 0 ? "Unnamed" : postScript);
    }

    private static string? ReadName(FontData names, int record)
    {
        if (record == 0) return null;
        var bytes = names.Bytes(names.U16(4) + names.U16(record + 10), Math.Min((int)names.U16(record + 8), MaxNameSize));
        return names.U16(record) == 1 ? Encoding.Latin1.GetString(bytes) : Encoding.BigEndianUnicode.GetString(bytes);
    }
}
