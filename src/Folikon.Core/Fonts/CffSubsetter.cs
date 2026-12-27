using System.Buffers.Binary;

namespace Folikon.Core.Fonts;

/// <summary>
/// Makes a small copy of CFF outlines with only the glyphs a document uses. The result is always
/// "CID-keyed", with each glyph's number as its CID, because viewers handle that form most reliably.
/// </summary>
internal static class CffSubsetter
{
    private const byte EndChar = 14;
    private const int FontNameOperator = 0x0C26, CidCountOperator = 0x0C22, FontMatrixOperator = 0x0C07;

    // The first 391 string numbers are predefined. These are the ones added below.
    private const int AdobeString = 391, IdentityString = 392, FontNameString = 393;

    /// <summary>Settings without references to names or offsets, which can be copied as they are.</summary>
    private static readonly int[] CopiedTopOperators = [5, 0x0C01, 0x0C02, 0x0C03, 0x0C04, 0x0C05, 0x0C06, FontMatrixOperator, 0x0C08];

    public static byte[] Subset(FontFace font, IReadOnlySet<ushort> glyphs) => Subset(font.File.Require("CFF "), glyphs);

    public static byte[] Subset(FontData table, IReadOnlySet<ushort> glyphs)
    {
        var font = CffFile.Parse(table);
        var count = glyphs.Append((ushort)0).Max() + 1;
        if (count > font.CharStrings.Count) throw FontData.Damaged();

        var strings = Index(["Adobe"u8.ToArray(), "Identity"u8.ToArray(), font.Name.ToArray()]);
        var charset = Charset(count);
        var select = FontSelect(font, count);
        var charStrings = Index([.. Enumerable.Range(0, count).Select(glyph =>
            glyph == 0 || glyphs.Contains((ushort)glyph) ? font.CharStrings[glyph].ToArray() : [EndChar])]);
        var privates = font.FontDictionaries.Select(Private).ToList();

        // Offsets are always written with five bytes, so sizes are known before the offsets are.
        byte[] start = [1, 0, 4, 4, .. Index([font.Name.ToArray()])];
        var topSize = Index([Top(font, count, 0, 0, 0, 0)]).Length;
        var charsetAt = start.Length + topSize + strings.Length + font.GlobalSubroutines.Raw.Length;
        var selectAt = charsetAt + charset.Length;
        var charStringsAt = selectAt + select.Length;
        var position = charStringsAt + charStrings.Length;
        var dictionaries = new List<byte[]>();
        for (var i = 0; i < privates.Count; i++)
        {
            dictionaries.Add(FontDictionary(font.IsCidKeyed ? font.FontDictionaries[i] : null, privates[i].DictionarySize, position));
            position += privates[i].Bytes.Length;
        }

        var result = new MemoryStream();
        result.Write(start);
        result.Write(Index([Top(font, count, charsetAt, selectAt, charStringsAt, position)]));
        result.Write(strings);
        result.Write(font.GlobalSubroutines.Raw);
        result.Write(charset);
        result.Write(select);
        result.Write(charStrings);
        foreach (var (bytes, _) in privates) result.Write(bytes);
        result.Write(Index(dictionaries));
        return result.ToArray();
    }

    private static byte[] Top(CffFile font, int count, int charsetAt, int selectAt, int charStringsAt, int fontArrayAt)
    {
        var top = new List<byte>();
        Add(top, CffFile.RosOperator, AdobeString, IdentityString, 0); // must come first
        foreach (var entry in font.Top.Where(e => CopiedTopOperators.Contains(e.Operator))) Add(top, entry);
        Add(top, CidCountOperator, count);
        Add(top, CffFile.CharsetOperator, charsetAt);
        Add(top, CffFile.FontSelectOperator, selectAt);
        Add(top, CffFile.CharStringsOperator, charStringsAt);
        Add(top, CffFile.FontArrayOperator, fontArrayAt);
        return [.. top];
    }

    private static byte[] FontDictionary(CffFontDictionary? original, int privateSize, int privateAt)
    {
        var dictionary = new List<byte>();
        Add(dictionary, FontNameOperator, FontNameString);
        foreach (var entry in original?.Entries.Where(e => e.Operator == FontMatrixOperator) ?? []) Add(dictionary, entry);
        Add(dictionary, CffFile.PrivateOperator, privateSize, privateAt);
        return [.. dictionary];
    }

    /// <summary>The settings followed directly by the subroutines they refer to.</summary>
    private static (byte[] Bytes, int DictionarySize) Private(CffFontDictionary font)
    {
        const int subroutinesEntrySize = 6;
        var settings = new List<byte>();
        foreach (var entry in font.Private.Where(e => e.Operator != CffFile.SubroutinesOperator)) Add(settings, entry);
        if (font.LocalSubroutines.Count == 0) return ([.. settings], settings.Count);
        Add(settings, CffFile.SubroutinesOperator, settings.Count + subroutinesEntrySize);
        return ([.. settings, .. font.LocalSubroutines.Raw], settings.Count);
    }

    /// <summary>Says that every glyph's CID is its own number.</summary>
    private static byte[] Charset(int count)
    {
        if (count == 1) return [0];
        var charset = new byte[5];
        charset[0] = 2;
        BinaryPrimitives.WriteUInt16BigEndian(charset.AsSpan(1), 1);
        BinaryPrimitives.WriteUInt16BigEndian(charset.AsSpan(3), (ushort)(count - 2));
        return charset;
    }

    private static byte[] FontSelect(CffFile font, int count)
    {
        var ranges = new List<(int First, int Font)>();
        for (var glyph = 0; glyph < count; glyph++)
        {
            var which = font.GetFontDictionary(glyph);
            if (ranges.Count == 0 || ranges[^1].Font != which) ranges.Add((glyph, which));
        }
        var select = new byte[5 + 3 * ranges.Count];
        select[0] = 3;
        BinaryPrimitives.WriteUInt16BigEndian(select.AsSpan(1), (ushort)ranges.Count);
        for (var i = 0; i < ranges.Count; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(select.AsSpan(3 + 3 * i), (ushort)ranges[i].First);
            select[5 + 3 * i] = (byte)ranges[i].Font;
        }
        BinaryPrimitives.WriteUInt16BigEndian(select.AsSpan(select.Length - 2), (ushort)count);
        return select;
    }

    private static byte[] Index(IReadOnlyList<byte[]> items)
    {
        if (items.Count == 0) return [0, 0];
        var size = items.Sum(i => i.Length);
        var offsetSize = (size + 1) switch { <= 0xFF => 1, <= 0xFFFF => 2, <= 0xFFFFFF => 3, _ => 4 };
        var result = new byte[3 + (items.Count + 1) * offsetSize + size];
        BinaryPrimitives.WriteUInt16BigEndian(result, (ushort)items.Count);
        result[2] = (byte)offsetSize;
        int offset = 1, content = 3 + (items.Count + 1) * offsetSize;
        for (var i = 0; i <= items.Count; i++)
        {
            for (var b = 0; b < offsetSize; b++) result[3 + i * offsetSize + b] = (byte)(offset >> 8 * (offsetSize - 1 - b));
            if (i == items.Count) break;
            items[i].CopyTo(result, content + offset - 1);
            offset += items[i].Length;
        }
        return result;
    }

    private static void Add(List<byte> dictionary, CffEntry entry)
    {
        dictionary.AddRange(entry.Operands.Span);
        AddOperator(dictionary, entry.Operator);
    }

    private static void Add(List<byte> dictionary, int which, params ReadOnlySpan<int> numbers)
    {
        Span<byte> bytes = stackalloc byte[5];
        foreach (var number in numbers)
        {
            bytes[0] = 29;
            BinaryPrimitives.WriteInt32BigEndian(bytes[1..], number);
            dictionary.AddRange(bytes);
        }
        AddOperator(dictionary, which);
    }

    private static void AddOperator(List<byte> dictionary, int which)
    {
        if (which >= 0x0C00) dictionary.Add(12);
        dictionary.Add((byte)which);
    }
}
