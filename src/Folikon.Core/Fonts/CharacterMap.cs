namespace Folikon.Core.Fonts;

/// <summary>Finds the glyph for a character in the font's 'cmap' table (formats 4 and 12).</summary>
internal sealed class CharacterMap
{
    private readonly FontData _table;
    private readonly bool _isFormat12;

    private CharacterMap(FontData table, bool isFormat12) => (_table, _isFormat12) = (table, isFormat12);

    public static CharacterMap Load(FontData cmap)
    {
        CharacterMap? basic = null;
        var count = cmap.U16(2);
        for (var i = 0; i < count; i++)
        {
            var record = 4 + i * 8;
            var isUnicode = (cmap.U16(record), cmap.U16(record + 2)) is (0, _) or (3, 1) or (3, 10);
            if (!isUnicode) continue;
            var subtable = cmap.Slice(cmap.Offset32(record + 4));
            var format = subtable.U16(0);
            if (format == 12) return new(subtable, isFormat12: true);
            if (format == 4) basic ??= new(subtable, isFormat12: false);
        }
        return basic ?? throw new FontException("The font has no Unicode character map, so Folikon cannot find its letters. Symbol fonts of this kind are not supported.");
    }

    /// <summary>The glyph for a code point, or 0 if the font does not have it.</summary>
    public int Find(int codePoint) => _isFormat12 ? FindInGroups(codePoint) : codePoint <= 0xFFFF ? FindInSegments(codePoint) : 0;

    private int FindInGroups(int codePoint)
    {
        int low = 0, high = _table.Offset32(12) - 1;
        while (low <= high)
        {
            var middle = (low + high) / 2;
            var group = (int)Math.Min(16L + middle * 12L, int.MaxValue - 16);
            if (codePoint < _table.U32(group)) high = middle - 1;
            else if (codePoint > _table.U32(group + 4)) low = middle + 1;
            else return (int)Math.Min(_table.U32(group + 8) + (long)codePoint - _table.U32(group), int.MaxValue);
        }
        return 0;
    }

    private int FindInSegments(int codePoint)
    {
        var count = _table.U16(6) / 2;
        const int ends = 14;
        int starts = ends + 2 * count + 2, deltas = starts + 2 * count, ranges = deltas + 2 * count;
        int low = 0, high = count - 1;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (_table.U16(ends + 2 * middle) < codePoint) low = middle + 1;
            else high = middle;
        }
        if (count == 0 || codePoint > _table.U16(ends + 2 * low)) return 0;
        var start = _table.U16(starts + 2 * low);
        if (codePoint < start) return 0;

        var delta = _table.U16(deltas + 2 * low);
        var range = _table.U16(ranges + 2 * low);
        if (range == 0) return (codePoint + delta) & 0xFFFF;
        var glyph = _table.U16(ranges + 2 * low + range + 2 * (codePoint - start));
        return glyph == 0 ? 0 : (glyph + delta) & 0xFFFF;
    }
}
