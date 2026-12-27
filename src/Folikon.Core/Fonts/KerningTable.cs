using Folikon.Core.Fonts.Layout;

namespace Folikon.Core.Fonts;

/// <summary>
/// The 'kern' table, in which fonts stored the spacing of letter pairs before 'GPOS' existed. Many
/// fonts in use still have only this table. Where the format leaves room, this follows HarfBuzz.
/// </summary>
internal sealed class KerningTable
{
    private const int PairSize = 6;
    private const int SearchWork = 8; // Finding a pair takes about this many steps.

    private readonly List<(FontData Pairs, int Count)> _lists;

    private KerningTable(List<(FontData Pairs, int Count)> lists) => _lists = lists;

    /// <summary>Returns null if the font has no kerning that Folikon can read. Damage counts as the end of the table.</summary>
    public static KerningTable? Load(FontFace font)
    {
        const int tableHeaderSize = 4, listHeaderSize = 14;
        const int horizontal = 0x01, acrossTheLine = 0x04, kinds = 0xFF00;
        if (!font.File.TryGetData("kern", out var table) || table.Length < tableHeaderSize || table.U16(0) != 0) return null;

        var lists = new List<(FontData, int)>();
        var remaining = (int)table.U16(2);
        for (var at = tableHeaderSize; remaining > 0 && at + listHeaderSize <= table.Length; remaining--)
        {
            int size = table.U16(at + 2), coverage = table.U16(at + 4);
            if ((coverage & kinds) == 0 && (coverage & (horizontal | acrossTheLine)) == horizontal)
            {
                // The size is too small a number for long lists, so the number of pairs is what counts.
                var pairs = table.Slice(at + listHeaderSize);
                lists.Add((pairs, Math.Min((int)table.U16(at + 6), pairs.Length / PairSize)));
            }
            if (size < listHeaderSize) break;
            at += size;
        }
        return lists.Count == 0 ? null : new(lists);
    }

    /// <summary>Moves neighbouring glyphs together or apart.</summary>
    public void Apply(GlyphBuffer buffer)
    {
        foreach (var list in _lists)
        {
            for (int first = 0, second; first < buffer.Count; first = second)
            {
                buffer.Spend(SearchWork);
                second = first + 1;
                for (; second < buffer.Count && (buffer[second].Class == GlyphClass.Mark || buffer[second].IsInvisible); second++) buffer.Spend();
                if (second == buffer.Count) break;

                var distance = Find(list, buffer[first].Glyph, buffer[second].Glyph);
                if (distance == 0) continue;
                // HarfBuzz gives half of the distance to each glyph.
                var half = distance >> 1;
                buffer[first].AdvanceX += half;
                buffer[second].AdvanceX += distance - half;
                buffer[second].OffsetX += distance - half;
            }
        }
    }

    private static int Find((FontData Pairs, int Count) list, ushort left, ushort right)
    {
        var pair = (uint)left << 16 | right;
        int low = 0, high = list.Count - 1;
        while (low <= high)
        {
            var middle = (low + high) / 2;
            var value = list.Pairs.U32(middle * PairSize);
            if (pair < value) high = middle - 1;
            else if (pair > value) low = middle + 1;
            else return list.Pairs.I16(middle * PairSize + 4);
        }
        return 0;
    }
}
