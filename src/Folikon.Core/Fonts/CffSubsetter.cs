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

    public static byte[] Subset(FontFace font, IReadOnlySet<ushort> glyphs) => Subset(font.Cff, glyphs);

    public static byte[] Subset(FontData table, IReadOnlySet<ushort> glyphs) => Subset(CffFile.Parse(table), glyphs);

    /// <summary>Throws a <see cref="FontException"/> if the glyph is damaged.</summary>
    public static void CheckOutline(CffFile font, ushort glyph)
    {
        font.CharStrings.GetItem(glyph);
        new CffAccents(font).Join(glyph);
    }

    private static byte[] Subset(CffFile font, IReadOnlySet<ushort> glyphs)
    {
        var count = glyphs.Append((ushort)0).Max() + 1;
        if (count > font.CharStrings.Count) throw FontData.Damaged();

        var strings = Index(["Adobe"u8.ToArray(), "Identity"u8.ToArray(), font.Name.ToArray()]);
        var charset = Charset(count);
        var select = FontSelect(font, count);
        var used = Enumerable.Range(0, count).Where(g => g == 0 || glyphs.Contains((ushort)g)).ToHashSet();
        // Glyphs never overlap, so together they cannot be larger than the list they are in.
        if (used.Sum(g => (long)font.CharStrings.GetItem(g).Length) > font.CharStrings.Size) throw FontData.Damaged();
        var accents = new CffAccents(font);
        var charStrings = Index([.. Enumerable.Range(0, count).Select(g => used.Contains(g) ? accents.Join(g) ?? font.CharStrings[g].ToArray() : [EndChar])]);

        // Offsets are always written with five bytes, so sizes are known before the offsets are.
        byte[] start = [1, 0, 4, 4, .. Index([font.Name.ToArray()])];
        var topSize = Index([Top(font, count, 0, 0, 0, 0)]).Length;
        var charsetAt = start.Length + topSize + strings.Length + font.GlobalSubroutines.Raw.Length;
        var selectAt = charsetAt + charset.Length;
        var charStringsAt = selectAt + select.Length;
        var (settings, dictionaries) = FontDictionaries(font, charStringsAt + charStrings.Length);
        var fontArrayAt = charStringsAt + charStrings.Length + settings.Length;

        var result = new MemoryStream();
        result.Write(start);
        result.Write(Index([Top(font, count, charsetAt, selectAt, charStringsAt, fontArrayAt)]));
        result.Write(strings);
        result.Write(font.GlobalSubroutines.Raw);
        result.Write(charset);
        result.Write(select);
        result.Write(charStrings);
        result.Write(settings);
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

    /// <summary>
    /// The font dictionaries, and the data they refer to: first the settings of each one, then the subroutines.
    /// Dictionaries that share subroutines in the original also do so here.
    /// </summary>
    private static (byte[] Data, List<byte[]> Dictionaries) FontDictionaries(CffFile font, int dataAt)
    {
        var sizes = font.FontDictionaries.Select(d => Settings(d, 0).Length).ToList();
        var subroutinesAt = new Dictionary<CffIndex, int>();
        var end = dataAt + sizes.Sum();
        foreach (var subroutines in font.FontDictionaries.Select(d => d.LocalSubroutines).Where(s => s.Count > 0))
            if (subroutinesAt.TryAdd(subroutines, end)) end += subroutines.Size;

        var data = new MemoryStream();
        var dictionaries = new List<byte[]>();
        var position = dataAt;
        foreach (var (i, original) in font.FontDictionaries.Index())
        {
            data.Write(Settings(original, subroutinesAt.GetValueOrDefault(original.LocalSubroutines) - position));
            dictionaries.Add(FontDictionary(font.IsCidKeyed ? original : null, sizes[i], position));
            position += sizes[i];
        }
        foreach (var subroutines in subroutinesAt.Keys) data.Write(subroutines.Raw);
        return (data.ToArray(), dictionaries);
    }

    private static byte[] FontDictionary(CffFontDictionary? original, int privateSize, int privateAt)
    {
        var dictionary = new List<byte>();
        Add(dictionary, FontNameOperator, FontNameString);
        foreach (var entry in original?.Entries.Where(e => e.Operator == FontMatrixOperator) ?? []) Add(dictionary, entry);
        Add(dictionary, CffFile.PrivateOperator, privateSize, privateAt);
        return [.. dictionary];
    }

    /// <param name="font">The dictionary whose drawing settings are copied.</param>
    /// <param name="subroutinesAt">Where the subroutines are, counted from the start of the settings.</param>
    private static byte[] Settings(CffFontDictionary font, int subroutinesAt)
    {
        var settings = new List<byte>();
        foreach (var entry in font.Private.Where(e => e.Operator != CffFile.SubroutinesOperator)) Add(settings, entry);
        if (font.LocalSubroutines.Count > 0) Add(settings, CffFile.SubroutinesOperator, subroutinesAt);
        return [.. settings];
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
