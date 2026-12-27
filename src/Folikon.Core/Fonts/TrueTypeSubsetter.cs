using System.Buffers.Binary;
using System.Text;

namespace Folikon.Core.Fonts;

/// <summary>
/// Makes a small copy of a TrueType font with only the glyphs a document uses. Glyphs keep their
/// numbers, so the PDF can refer to them directly; unused ones become empty.
/// </summary>
internal static class TrueTypeSubsetter
{
    private const int LocaFormatAt = 50, ChecksumAt = 8;

    public static byte[] Subset(FontFace font, IReadOnlySet<ushort> glyphs)
    {
        var file = font.File;
        var outlines = new Outlines(file);
        var used = WithParts(outlines, glyphs, font.GlyphCount);
        var count = used.Max + 1;

        var glyf = new MemoryStream();
        var offsets = new int[count + 1];
        for (var glyph = 0; glyph < count; glyph++)
        {
            offsets[glyph] = (int)glyf.Length;
            if (!used.Contains(glyph)) continue;
            glyf.Write(outlines[glyph].Span);
            while (glyf.Length % 4 != 0) glyf.WriteByte(0);
        }
        offsets[count] = (int)glyf.Length;
        var isLong = glyf.Length > 2 * ushort.MaxValue;

        var head = file.Require("head").Memory.ToArray();
        head.AsSpan(ChecksumAt, 4).Clear();
        BinaryPrimitives.WriteInt16BigEndian(head.AsSpan(LocaFormatAt), (short)(isLong ? 1 : 0));
        var maxp = file.Require("maxp").Memory.ToArray();
        BinaryPrimitives.WriteUInt16BigEndian(maxp.AsSpan(4), (ushort)count);
        var hhea = file.Require("hhea").Memory.ToArray();
        BinaryPrimitives.WriteUInt16BigEndian(hhea.AsSpan(34), (ushort)count);

        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["glyf"] = glyf.ToArray(),
            ["head"] = head,
            ["hhea"] = hhea,
            ["hmtx"] = Widths(font, used, count),
            ["loca"] = Locations(offsets, isLong),
            ["maxp"] = maxp,
        };
        foreach (var tag in new[] { "cvt ", "fpgm", "prep" })
            if (file.TryGetTable(tag, out var hints)) tables[tag] = hints.ToArray();
        return Assemble(tables);
    }

    /// <summary>Throws a <see cref="FontException"/> if the glyph or one of its parts is damaged.</summary>
    public static void CheckOutline(FontFace font, ushort glyph) => WithParts(new Outlines(font.File), [glyph], font.GlyphCount);

    /// <summary>The complete font, for fonts that must not be reduced. Fonts in a collection are taken out of it.</summary>
    public static ReadOnlyMemory<byte> WholeFont(FontFace font)
    {
        if (!font.File.IsCollection) return font.File.Data;
        // Tables of one font can share data, but only few do. Without a limit the result could be thousands of times larger.
        if (font.File.Tags.Sum(t => (long)font.File.Require(t).Length) > 2L * font.File.Data.Length) throw FontData.Damaged();
        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var tag in font.File.Tags) tables[tag] = font.File.Require(tag).Memory.ToArray();
        tables["head"].AsSpan(ChecksumAt, 4).Clear();
        return Assemble(tables);
    }

    /// <summary>Glyph outlines in the original font.</summary>
    private sealed class Outlines(SfntFile file)
    {
        private readonly FontData _glyf = file.Require("glyf"), _loca = file.Require("loca");
        private readonly bool _isLong = file.Require("head").I16(LocaFormatAt) != 0;

        /// <summary>The size of all outlines together.</summary>
        public int TotalSize => _glyf.Length;

        public FontData this[int glyph]
        {
            get
            {
                var start = OffsetOf(glyph);
                return _glyf.Slice(start, OffsetOf(glyph + 1) - start);
            }
        }

        private int OffsetOf(int glyph) => _isLong ? (int)Math.Min(_loca.U32(4 * glyph), int.MaxValue) : 2 * _loca.U16(2 * glyph);
    }

    /// <summary>Adds glyph 0 and the parts of glyphs that are built from others, such as ü from u and dots.</summary>
    private static SortedSet<int> WithParts(Outlines outlines, IEnumerable<ushort> glyphs, int glyphCount)
    {
        var used = new SortedSet<int>();
        var waiting = new Stack<int>(glyphs.Select(g => (int)g).Append(0));
        long size = 0;
        while (waiting.TryPop(out var glyph))
        {
            if (glyph >= glyphCount) throw FontData.Damaged();
            if (!used.Add(glyph)) continue;
            var outline = outlines[glyph];
            // Outlines never overlap, so together they cannot be larger than the table.
            if ((size += outline.Length) > outlines.TotalSize) throw FontData.Damaged();
            if (outline.Length == 0 || outline.I16(0) >= 0) continue;

            const int wordArguments = 0x01, oneScale = 0x08, moreParts = 0x20, twoScales = 0x40, matrix = 0x80;
            var at = 10;
            int flags;
            do
            {
                flags = outline.U16(at);
                waiting.Push(outline.U16(at + 2));
                at += 4 + ((flags & wordArguments) != 0 ? 4 : 2);
                at += (flags & oneScale) != 0 ? 2 : (flags & twoScales) != 0 ? 4 : (flags & matrix) != 0 ? 8 : 0;
            }
            while ((flags & moreParts) != 0);
        }
        return used;
    }

    private static byte[] Widths(FontFace font, SortedSet<int> used, int count)
    {
        var original = font.File.Require("hmtx");
        var fullCount = font.File.Require("hhea").U16(34);
        var result = new byte[4 * count];
        foreach (var glyph in used)
        {
            BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(4 * glyph), (ushort)font.GetAdvance((ushort)glyph));
            // Glyphs after the last full entry share its width and only store their left margin.
            var margin = glyph < fullCount ? original.I16(4 * glyph + 2) : original.I16(4 * fullCount + 2 * (glyph - fullCount));
            BinaryPrimitives.WriteInt16BigEndian(result.AsSpan(4 * glyph + 2), margin);
        }
        return result;
    }

    private static byte[] Locations(int[] offsets, bool isLong)
    {
        var result = new byte[offsets.Length * (isLong ? 4 : 2)];
        for (var i = 0; i < offsets.Length; i++)
        {
            if (isLong) BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(4 * i), offsets[i]);
            else BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(2 * i), (ushort)(offsets[i] / 2));
        }
        return result;
    }

    private static byte[] Assemble(SortedDictionary<string, byte[]> tables)
    {
        var headerSize = 12 + 16 * tables.Count;
        var result = new byte[headerSize + tables.Values.Sum(t => Aligned(t.Length))];
        BinaryPrimitives.WriteUInt32BigEndian(result, 0x00010000);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(4), (ushort)tables.Count);
        var power = (int)Math.Log2(tables.Count);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(6), (ushort)(16 << power));
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(8), (ushort)power);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(10), (ushort)(16 * tables.Count - (16 << power)));

        int record = 12, position = headerSize, head = 0;
        foreach (var (tag, data) in tables)
        {
            if (tag == "head") head = position;
            Encoding.ASCII.GetBytes(tag, result.AsSpan(record));
            BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(record + 4), Checksum(data));
            BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(record + 8), position);
            BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(record + 12), data.Length);
            data.CopyTo(result, position);
            record += 16;
            position += Aligned(data.Length);
        }
        BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(head + ChecksumAt), 0xB1B0AFBA - Checksum(result));
        return result;
    }

    private static int Aligned(int length) => (length + 3) & ~3;

    private static uint Checksum(ReadOnlySpan<byte> data)
    {
        uint sum = 0;
        for (; data.Length >= 4; data = data[4..]) sum += BinaryPrimitives.ReadUInt32BigEndian(data);
        for (var i = 0; i < data.Length; i++) sum += (uint)data[i] << (24 - 8 * i);
        return sum;
    }
}
