namespace Folikon.Core.Fonts;

/// <summary>A list of byte strings, the basic building block of CFF data.</summary>
internal sealed class CffIndex
{
    public static readonly CffIndex Empty = new(default, 0, 1, 0);

    private readonly FontData _data;
    private readonly int _offsetSize, _contentAt;

    private CffIndex(FontData data, int count, int offsetSize, int contentAt)
    {
        (_data, Count, _offsetSize, _contentAt) = (data, count, offsetSize, contentAt);
        Size = count == 0 ? 2 : contentAt + OffsetOf(count);
        _data.Slice(0, Math.Min(Size, _data.Length));
    }

    public int Count { get; }

    /// <summary>The number of bytes the list takes up in the file.</summary>
    public int Size { get; }

    public ReadOnlySpan<byte> this[int index] => GetItem(index).Span;

    public FontData GetItem(int index)
    {
        if ((uint)index >= (uint)Count) throw FontData.Damaged();
        var start = OffsetOf(index);
        return _data.Slice(_contentAt + start, OffsetOf(index + 1) - start);
    }

    /// <summary>The complete list, for copying it unchanged.</summary>
    public ReadOnlySpan<byte> Raw => Count == 0 ? [0, 0] : _data.Bytes(0, Size);

    public static CffIndex Parse(FontData data)
    {
        var count = data.U16(0);
        if (count == 0) return Empty;
        var offsetSize = data.U8(2);
        if (offsetSize is < 1 or > 4) throw FontData.Damaged();
        var index = new CffIndex(data, count, offsetSize, 3 + (count + 1) * offsetSize);
        if (index.Size > data.Length) throw FontData.Damaged();
        return index;
    }

    /// <summary>The offset of an item, counted from the first byte of the content.</summary>
    private int OffsetOf(int index)
    {
        long value = 0;
        foreach (var b in _data.Bytes(3 + index * _offsetSize, _offsetSize)) value = value << 8 | b;
        return value >= 1 && value <= _data.Length ? (int)value - 1 : throw FontData.Damaged();
    }
}

/// <summary>One setting in a CFF dictionary. Two-byte operators are 0x0C00 plus their second byte.</summary>
internal readonly record struct CffEntry(int Operator, ReadOnlyMemory<byte> Operands)
{
    /// <summary>The operands as whole numbers. Fractions, which Folikon only copies, become 0.</summary>
    public List<int> Numbers()
    {
        var data = new FontData(Operands);
        var numbers = new List<int>();
        for (var i = 0; i < data.Length;)
        {
            int first = data.U8(i++);
            switch (first)
            {
                case >= 32 and <= 246: numbers.Add(first - 139); break;
                case >= 247 and <= 250: numbers.Add((first - 247) * 256 + data.U8(i++) + 108); break;
                case >= 251 and <= 254: numbers.Add(-(first - 251) * 256 - data.U8(i++) - 108); break;
                case 28: numbers.Add(data.I16(i)); i += 2; break;
                case 29: numbers.Add((int)data.U32(i)); i += 4; break;
                case 30:
                    while ((data.U8(i++) & 0x0F) != 0x0F) { }
                    numbers.Add(0);
                    break;
                default: throw FontData.Damaged();
            }
        }
        return numbers;
    }

    public static List<CffEntry> ParseAll(FontData data)
    {
        var entries = new List<CffEntry>();
        var start = 0;
        for (var i = 0; i < data.Length;)
        {
            int first = data.U8(i);
            if (first <= 21)
            {
                var operands = data.Slice(start, i - start).Memory;
                var isLong = first == 12;
                entries.Add(new(isLong ? 0x0C00 | data.U8(i + 1) : first, operands));
                i += isLong ? 2 : 1;
                start = i;
            }
            else if (first == 30)
            {
                i++;
                while ((data.U8(i++) & 0x0F) != 0x0F) { }
            }
            else i += first switch { 28 => 3, 29 => 5, >= 247 => 2, _ => 1 };
        }
        return entries;
    }
}

/// <summary>Drawing settings shared by a group of glyphs.</summary>
internal sealed record CffFontDictionary(List<CffEntry> Entries, List<CffEntry> Private, CffIndex LocalSubroutines);

/// <summary>The outlines of an OpenType font in Compact Font Format ('CFF ' table).</summary>
internal sealed class CffFile
{
    public const int CharsetOperator = 15, CharStringsOperator = 17, PrivateOperator = 18, SubroutinesOperator = 19,
        RosOperator = 0x0C1E, FontArrayOperator = 0x0C24, FontSelectOperator = 0x0C25;

    // Glyphs refer to font dictionaries with one byte. Settings are a few hundred bytes in real fonts.
    private const int MaxFontDictionaries = 256, MaxSettingsSize = 8192;

    private readonly FontData _data;
    private readonly int _charsetAt, _fontSelectAt;
    private readonly Dictionary<int, CffIndex> _subroutines = [];
    private readonly Lazy<int[]> _names;

    private CffFile(FontData data)
    {
        _data = data;
        var names = CffIndex.Parse(data.Slice(data.U8(2)));
        var position = data.U8(2) + names.Size;
        var tops = CffIndex.Parse(data.Slice(position));
        position += tops.Size;
        position += CffIndex.Parse(data.Slice(position)).Size; // names of glyphs and the like
        GlobalSubroutines = CffIndex.Parse(data.Slice(position));

        Name = names.GetItem(0).Memory;
        Top = CffEntry.ParseAll(tops.GetItem(0));
        IsCidKeyed = Top.Any(e => e.Operator == RosOperator);
        CharStrings = CffIndex.Parse(data.Slice(NumberOf(Top, CharStringsOperator) ?? throw FontData.Damaged()));
        if (CharStrings.Count == 0) throw FontData.Damaged();
        _charsetAt = NumberOf(Top, CharsetOperator) ?? 0;
        _names = new(ReadCharset);

        if (IsCidKeyed)
        {
            _fontSelectAt = NumberOf(Top, FontSelectOperator) ?? throw FontData.Damaged();
            var dictionaries = CffIndex.Parse(data.Slice(NumberOf(Top, FontArrayOperator) ?? throw FontData.Damaged()));
            if (dictionaries.Count > MaxFontDictionaries) throw FontData.Damaged();
            FontDictionaries = [.. Enumerable.Range(0, dictionaries.Count).Select(i => ReadFontDictionary(CffEntry.ParseAll(dictionaries.GetItem(i))))];
        }
        else FontDictionaries = [ReadFontDictionary(Top)];
    }

    public ReadOnlyMemory<byte> Name { get; }
    public List<CffEntry> Top { get; }

    /// <summary>True if glyphs are found by number instead of by name.</summary>
    public bool IsCidKeyed { get; }

    public CffIndex CharStrings { get; }
    public CffIndex GlobalSubroutines { get; }
    public IReadOnlyList<CffFontDictionary> FontDictionaries { get; }

    public static CffFile Parse(FontData data) => new(data);

    /// <summary>The number by which a PDF refers to a glyph, if the font is CID-keyed.</summary>
    public int GetCid(int glyph) => _names.Value[glyph];

    /// <summary>The glyph with a name, given by the name's number, or null if there is none.</summary>
    public int? FindNamedGlyph(int name) => Array.IndexOf(_names.Value, name) is >= 0 and var glyph ? glyph : null;

    /// <summary>For each glyph the number of its name or, in CID-keyed fonts, its CID.</summary>
    private int[] ReadCharset()
    {
        const int predefinedCharsets = 3;
        if (_charsetAt < predefinedCharsets) return [.. Enumerable.Range(0, CharStrings.Count)];
        var names = new int[CharStrings.Count];
        var charset = _data.Slice(_charsetAt);
        var format = charset.U8(0);
        for (int glyph = 1, at = 1; glyph < names.Length;)
        {
            int first = charset.U16(at), more = format switch { 0 => 0, 1 => charset.U8(at + 2), _ => charset.U16(at + 2) };
            at += format switch { 0 => 2, 1 => 3, _ => 4 };
            for (var i = 0; i <= more && glyph < names.Length; i++) names[glyph++] = first + i;
        }
        return names;
    }

    /// <summary>Which entry of <see cref="FontDictionaries"/> a glyph uses.</summary>
    public int GetFontDictionary(int glyph)
    {
        if (!IsCidKeyed) return 0;
        var select = _data.Slice(_fontSelectAt);
        var result = 0;
        switch (select.U8(0))
        {
            case 0:
                result = select.U8(1 + glyph);
                break;
            case 3:
                // Each range starts at a glyph and ends where the next one starts.
                int low = 0, high = select.U16(1) - 1;
                while (low < high)
                {
                    var middle = (low + high + 1) / 2;
                    if (select.U16(3 + 3 * middle) <= glyph) low = middle;
                    else high = middle - 1;
                }
                result = select.U8(5 + 3 * low);
                break;
        }
        return result < FontDictionaries.Count ? result : throw FontData.Damaged();
    }

    private CffFontDictionary ReadFontDictionary(List<CffEntry> entries)
    {
        var place = entries.FirstOrDefault(e => e.Operator == PrivateOperator).Numbers();
        if (place.Count != 2) return new(entries, [], CffIndex.Empty);
        if (place[0] > MaxSettingsSize) throw FontData.Damaged();
        var settings = CffEntry.ParseAll(_data.Slice(place[1], place[0]));
        var subroutines = NumberOf(settings, SubroutinesOperator) is { } offset
            ? ReadSubroutines((int)Math.Clamp((long)place[1] + offset, -1, int.MaxValue))
            : CffIndex.Empty;
        return new(entries, settings, subroutines);
    }

    /// <summary>Font dictionaries may use the same subroutines, which are then the same object.</summary>
    private CffIndex ReadSubroutines(int offset)
    {
        if (_subroutines.TryGetValue(offset, out var known)) return known;
        _subroutines[offset] = CffIndex.Parse(_data.Slice(offset));
        // Different lists never overlap, so together they cannot be larger than the table.
        return _subroutines.Values.Sum(s => (long)s.Size) <= _data.Length ? _subroutines[offset] : throw FontData.Damaged();
    }

    private static int? NumberOf(List<CffEntry> entries, int which) =>
        entries.FirstOrDefault(e => e.Operator == which).Numbers() is [var number, ..] ? number : null;
}
