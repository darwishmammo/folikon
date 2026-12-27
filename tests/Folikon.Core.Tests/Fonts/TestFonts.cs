using System.Buffers.Binary;
using System.Text;
using Folikon.Core.Fonts;

namespace Folikon.Core.Tests.Fonts;

/// <summary>Font files for tests, and small edits to them.</summary>
internal static class TestFonts
{
    public static byte[] NotoRegular => Read("NotoSans-Regular.ttf");

    public static byte[] SourceSans => Read("SourceSans3-Regular.otf");

    public static byte[] Read(string file) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fonts", file));

    public static IEnumerable<(string Name, FontFace Face)> DefaultFaces =>
    [
        ("NotoSans-Regular.ttf", DefaultFonts.Regular), ("NotoSans-Bold.ttf", DefaultFonts.Bold),
        ("NotoSans-Italic.ttf", DefaultFonts.Italic), ("NotoSans-BoldItalic.ttf", DefaultFonts.BoldItalic),
    ];

    public static (int Offset, int Length) Table(byte[] font, string tag)
    {
        for (var i = 0; i < BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4)); i++)
        {
            var record = font.AsSpan(12 + i * 16);
            if (Encoding.ASCII.GetString(record[..4]) == tag)
                return (BinaryPrimitives.ReadInt32BigEndian(record[8..]), BinaryPrimitives.ReadInt32BigEndian(record[12..]));
        }
        throw new ArgumentException($"No table '{tag}'.");
    }

    public static byte[] WithEmbeddingRights(byte[] font, ushort fsType)
    {
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(Table(font, "OS/2").Offset + 8), fsType);
        return font;
    }

    /// <summary>A copy of the font whose character map lacks the given characters.</summary>
    public static FontFace Without(byte[] font, string characters)
    {
        var original = FontFace.Load(font);
        var entries = Enumerable.Range(0, 0x3000).Where(c => original.GetGlyph(c) != 0 && !characters.Contains((char)c)).ToList();
        var cmap = new byte[12 + 16 + 12 * entries.Count];
        BinaryPrimitives.WriteUInt16BigEndian(cmap.AsSpan(2), 1);
        BinaryPrimitives.WriteUInt16BigEndian(cmap.AsSpan(4), 3);
        BinaryPrimitives.WriteUInt16BigEndian(cmap.AsSpan(6), 10);
        BinaryPrimitives.WriteInt32BigEndian(cmap.AsSpan(8), 12);
        BinaryPrimitives.WriteUInt16BigEndian(cmap.AsSpan(12), 12);
        BinaryPrimitives.WriteInt32BigEndian(cmap.AsSpan(16), cmap.Length - 12);
        BinaryPrimitives.WriteInt32BigEndian(cmap.AsSpan(24), entries.Count);
        for (var i = 0; i < entries.Count; i++)
        {
            var group = cmap.AsSpan(28 + 12 * i);
            BinaryPrimitives.WriteInt32BigEndian(group, entries[i]);
            BinaryPrimitives.WriteInt32BigEndian(group[4..], entries[i]);
            BinaryPrimitives.WriteInt32BigEndian(group[8..], original.GetGlyph(entries[i]));
        }
        return FontFace.Load(WithTable(font, "cmap", cmap));
    }

    /// <summary>A copy of the font in which one table has other content.</summary>
    public static byte[] WithTable(byte[] font, string tag, byte[] content)
    {
        byte[] result = [.. font, .. content];
        for (var i = 0; i < BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4)); i++)
        {
            var record = result.AsSpan(12 + i * 16);
            if (Encoding.ASCII.GetString(record[..4]) != tag) continue;
            BinaryPrimitives.WriteInt32BigEndian(record[8..], font.Length);
            BinaryPrimitives.WriteInt32BigEndian(record[12..], content.Length);
            return result;
        }
        throw new ArgumentException($"No table '{tag}'.");
    }

    /// <summary>A copy of the font with some tables added, replaced or, if the content is null, removed.</summary>
    public static byte[] WithTables(byte[] font, params (string Tag, byte[]? Content)[] changes)
    {
        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        for (var i = 0; i < BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4)); i++)
        {
            var tag = Encoding.ASCII.GetString(font.AsSpan(12 + i * 16, 4));
            var (offset, length) = Table(font, tag);
            tables[tag] = font[offset..(offset + length)];
        }
        foreach (var (tag, content) in changes)
        {
            tables.Remove(tag);
            if (content is not null) tables[tag] = content;
        }

        var position = 12 + 16 * tables.Count;
        List<byte> header = [.. font.AsSpan(0, 4), (byte)(tables.Count >> 8), (byte)tables.Count, .. new byte[6]], data = [];
        foreach (var (tag, content) in tables)
        {
            header.AddRange(Encoding.ASCII.GetBytes(tag));
            foreach (var number in new[] { 0, position + data.Count, content.Length })
                header.AddRange([(byte)(number >> 24), (byte)(number >> 16), (byte)(number >> 8), (byte)number]);
            data.AddRange(content);
            while (data.Count % 4 != 0) data.Add(0);
        }
        return [.. header, .. data];
    }

    /// <summary>A 'kern' table with one list of pairs for each argument.</summary>
    public static byte[] KerningTable(FontFace font, params (string Pair, int Value)[][] subtables)
    {
        List<byte> table = [0, 0, 0, (byte)subtables.Length];
        foreach (var pairs in subtables)
        {
            const int headerSize = 14, pairSize = 6;
            const int horizontal = 1;
            int[] numbers = [0, headerSize + pairSize * pairs.Length, horizontal, pairs.Length, 0, 0, 0,
                .. pairs.Select(p => (Left: font.GetGlyph(p.Pair[0]), Right: font.GetGlyph(p.Pair[1]), p.Value)).OrderBy(p => (p.Left, p.Right))
                    .SelectMany(p => new int[] { p.Left, p.Right, p.Value })];
            foreach (var number in numbers) table.AddRange([(byte)(number >> 8), (byte)number]);
        }
        return [.. table];
    }

    /// <summary>Puts complete fonts into one .ttc file.</summary>
    public static byte[] Collection(params byte[][] fonts)
    {
        var headerSize = 12 + 4 * fonts.Length;
        var result = new byte[headerSize + fonts.Sum(f => f.Length)];
        "ttcf"u8.CopyTo(result);
        BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(4), 0x00010000);
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(8), fonts.Length);
        var position = headerSize;
        for (var f = 0; f < fonts.Length; f++)
        {
            BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(12 + 4 * f), position);
            fonts[f].CopyTo(result, position);
            for (var i = 0; i < BinaryPrimitives.ReadUInt16BigEndian(fonts[f].AsSpan(4)); i++)
            {
                var offset = result.AsSpan(position + 12 + i * 16 + 8);
                BinaryPrimitives.WriteInt32BigEndian(offset, BinaryPrimitives.ReadInt32BigEndian(offset) + position);
            }
            position += fonts[f].Length;
        }
        return result;
    }
}
