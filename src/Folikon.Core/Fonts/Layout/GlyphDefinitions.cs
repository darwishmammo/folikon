using System.Collections;
using Folikon.Core.Text;

namespace Folikon.Core.Fonts.Layout;

/// <summary>An OpenType coverage table: an ordered set of glyphs.</summary>
internal static class Coverage
{
    /// <summary>The glyph's position in the set, or -1.</summary>
    public static int Find(FontData table, ushort glyph)
    {
        var format = table.U16(0);
        int low = 0, high = table.U16(2) - 1;
        while (low <= high)
        {
            var middle = (low + high) / 2;
            if (format == 1)
            {
                var value = table.U16(4 + 2 * middle);
                if (value == glyph) return middle;
                if (glyph < value) high = middle - 1;
                else low = middle + 1;
            }
            else if (format == 2)
            {
                var range = 4 + 6 * middle;
                var start = table.U16(range);
                if (glyph < start) high = middle - 1;
                else if (glyph > table.U16(range + 2)) low = middle + 1;
                else return table.U16(range + 4) + glyph - start;
            }
            else return -1;
        }
        return -1;
    }

    /// <param name="spend">Counts the work, because ranges can overlap.</param>
    public static void AddTo(FontData table, BitArray glyphs, Action<long> spend)
    {
        var format = table.U16(0);
        var count = table.U16(2);
        for (var i = 0; i < count; i++)
        {
            var (start, end) = format switch
            {
                1 => (table.U16(4 + 2 * i), table.U16(4 + 2 * i)),
                2 => (table.U16(4 + 6 * i), table.U16(6 + 6 * i)),
                _ => ((ushort)1, (ushort)0),
            };
            spend(1 + Math.Max(0, end - start));
            for (int glyph = start; glyph <= end && glyph < glyphs.Length; glyph++) glyphs[glyph] = true;
        }
    }
}

/// <summary>An OpenType class definition table: a number for each glyph, 0 by default.</summary>
internal static class ClassDefinition
{
    /// <summary>False if part of the table is missing.</summary>
    public static bool IsComplete(FontData table) => table.Length >= 4 && table.U16(0) switch
    {
        1 => table.Length >= 6 && table.Length >= 6 + 2 * table.U16(4),
        2 => table.Length >= 4 + 6 * table.U16(2),
        _ => true,
    };

    public static int Get(FontData table, ushort glyph)
    {
        switch (table.U16(0))
        {
            case 1:
                var first = table.U16(2);
                return glyph >= first && glyph - first < table.U16(4) ? table.U16(6 + 2 * (glyph - first)) : 0;
            case 2:
                int low = 0, high = table.U16(2) - 1;
                while (low <= high)
                {
                    var middle = (low + high) / 2;
                    var range = 4 + 6 * middle;
                    if (glyph < table.U16(range)) high = middle - 1;
                    else if (glyph > table.U16(range + 2)) low = middle + 1;
                    else return table.U16(range + 4);
                }
                return 0;
            default:
                return 0;
        }
    }
}

/// <summary>The 'GDEF' table: which glyphs are letters, ligatures or accents.</summary>
internal sealed class GlyphDefinitions
{
    private readonly FontData? _classes, _markAttachmentClasses, _markSets;

    public GlyphDefinitions(FontFace font)
    {
        const int headerSize = 12, markSetsAt = 12;
        if (!font.File.TryGetData("GDEF", out var table) || table.Length < headerSize) return;
        // Some fonts in use contain a cut-off table. Text is still correct without it, so it is ignored, as HarfBuzz does.
        _classes = Part(4) is { } classes && ClassDefinition.IsComplete(classes) ? classes : null;
        _markAttachmentClasses = Part(10) is { } marks && ClassDefinition.IsComplete(marks) ? marks : null;
        if (table.U16(2) >= 2 && table.Length >= markSetsAt + 2) _markSets = Part(markSetsAt);

        FontData? Part(int offset) => table.U16(offset) is > 0 and var place && place < table.Length ? table.Slice(place) : null;
    }

    /// <summary>Sets the class of a glyph that comes straight from a character.</summary>
    public void Classify(ShapingGlyph glyph)
    {
        if (_classes is null)
            glyph.Class = glyph.IsMarkCharacter && !glyph.IsInvisible ? GlyphClass.Mark : GlyphClass.Base;
        else Update(glyph, GlyphClass.None);
    }

    /// <summary>Sets the class of a glyph that was replaced. The guess is used if the font does not say.</summary>
    public void Update(ShapingGlyph glyph, GlyphClass guess)
    {
        if (_classes is { } classes)
        {
            glyph.Class = (GlyphClass)ClassDefinition.Get(classes, glyph.Glyph);
            glyph.MarkAttachmentClass = glyph.Class == GlyphClass.Mark && _markAttachmentClasses is { } marks ? ClassDefinition.Get(marks, glyph.Glyph) : 0;
        }
        else if (guess != GlyphClass.None) glyph.Class = guess;
    }

    public bool IsInMarkSet(int set, ushort glyph)
    {
        if (_markSets is not { } sets || set >= sets.U16(2)) return false;
        var offset = sets.Offset32(4 + 4 * set);
        return Coverage.Find(sets.Slice(offset), glyph) >= 0;
    }
}
