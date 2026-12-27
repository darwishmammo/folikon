using System.Numerics;

namespace Folikon.Core.Fonts.Layout;

/// <summary>Applies 'GPOS' lookups, which move glyphs: kerning, and accents onto their letters.</summary>
internal sealed class Positioning(LayoutTable table, GlyphDefinitions definitions, GlyphBuffer buffer)
    : LookupRunner(table, definitions, buffer, ignoresNonJoiners: true)
{
    /// <summary>Gives accents and invisible characters no width, and turns their positions into shifts from where they would normally be drawn.</summary>
    public static void Finish(GlyphBuffer buffer)
    {
        for (var i = 0; i < buffer.Count; i++)
            if (buffer[i].Class == GlyphClass.Mark || buffer[i].IsInvisible) buffer[i].AdvanceX = 0;

        for (var i = 0; i < buffer.Count; i++)
        {
            var mark = buffer[i];
            if (mark.AttachedTo == 0) continue;
            // The glyph it sits on comes first, so its own position is already final.
            var target = buffer[i - mark.AttachedTo];
            mark.OffsetX += target.OffsetX;
            mark.OffsetY += target.OffsetY;
            for (var between = i - mark.AttachedTo; between < i; between++) mark.OffsetX -= buffer[between].AdvanceX;
        }
    }

    protected override int ApplyRule(Lookup lookup, FontData rule, int index)
    {
        if (lookup.Type is not (1 or 2 or 4 or 5 or 6)) return NotApplied;
        var covered = Coverage.Find(rule.Slice(rule.U16(2)), Buffer[index].Glyph);
        if (covered < 0) return NotApplied;
        return lookup.Type switch
        {
            1 => MoveOne(rule, index, covered),
            2 => MovePair(lookup, rule, index, covered),
            4 => AttachToLetter(rule, index, covered),
            5 => AttachToLigature(rule, index, covered),
            _ => AttachToAccent(lookup, rule, index, covered),
        };
    }

    private int MoveOne(FontData rule, int index, int covered)
    {
        var format = rule.U16(4);
        switch (rule.U16(0))
        {
            case 1: Move(Buffer[index], rule, 6, format); break;
            case 2 when covered < rule.U16(6): Move(Buffer[index], rule, 8 + covered * SizeOf(format), format); break;
            default: return NotApplied;
        }
        return index + 1;
    }

    private int MovePair(Lookup lookup, FontData rule, int index, int covered)
    {
        var next = FindMatch(lookup, index + 1, 1, new(GlyphMatcher.Kind.Any, default), 0, isNeighbour: false);
        if (next < 0) return NotApplied;
        var (first, second) = (Buffer[index], Buffer[next]);
        int format1 = rule.U16(4), format2 = rule.U16(6), size1 = SizeOf(format1), size2 = SizeOf(format2);

        switch (rule.U16(0))
        {
            case 1 when covered < rule.U16(8):
                var set = rule.Slice(rule.U16(10 + 2 * covered));
                int low = 0, high = set.U16(0) - 1, recordSize = 2 + size1 + size2;
                while (low <= high)
                {
                    var middle = (low + high) / 2;
                    var record = 2 + middle * recordSize;
                    var glyph = set.U16(record);
                    if (second.Glyph < glyph) high = middle - 1;
                    else if (second.Glyph > glyph) low = middle + 1;
                    else
                    {
                        Move(first, set, record + 2, format1);
                        Move(second, set, record + 2 + size1, format2);
                        return size2 > 0 ? next + 1 : next;
                    }
                }
                return NotApplied;
            case 2:
                var class1 = ClassDefinition.Get(rule.Slice(rule.U16(8)), first.Glyph);
                var class2 = ClassDefinition.Get(rule.Slice(rule.U16(10)), second.Glyph);
                int count1 = rule.U16(12), count2 = rule.U16(14);
                // Class 0 means "every other glyph", so a later rule may still have something to say.
                if (class2 == 0 || class1 >= count1 || class2 >= count2) return NotApplied;
                var values = 16 + (class1 * count2 + class2) * (size1 + size2);
                Move(first, rule, values, format1);
                Move(second, rule, values + size1, format2);
                return size2 > 0 ? next + 1 : next;
            default:
                return NotApplied;
        }
    }

    private int AttachToLetter(FontData rule, int index, int covered)
    {
        var bases = rule.Slice(rule.U16(4));
        for (var i = index - 1; i >= 0; i--)
        {
            Buffer.Spend();
            var glyph = Buffer[i];
            if (glyph.Class == GlyphClass.Mark || glyph.IsInvisible) continue;
            var letter = Coverage.Find(bases, glyph.Glyph);
            if (letter < 0 && IsLaterPart(i)) continue;
            return letter < 0 ? NotApplied : Attach(rule, index, covered, rule.Slice(rule.U16(10)), letter, i);
        }
        return NotApplied;
    }

    /// <summary>True for all but the first of several glyphs that replaced one. Accents go on the first.</summary>
    private bool IsLaterPart(int index)
    {
        var glyph = Buffer[index];
        if (!glyph.IsMultiplied || glyph.LigatureComponent == 0 || index == 0) return false;
        var previous = Buffer[index - 1];
        return previous.Class != GlyphClass.Mark && previous.IsMultiplied && previous.LigatureId == glyph.LigatureId
            && previous.LigatureComponent + 1 == glyph.LigatureComponent;
    }

    private int AttachToLigature(FontData rule, int index, int covered)
    {
        for (var i = index - 1; i >= 0; i--)
        {
            Buffer.Spend();
            var glyph = Buffer[i];
            if (glyph.Class == GlyphClass.Mark || glyph.IsInvisible) continue;
            var found = Coverage.Find(rule.Slice(rule.U16(4)), glyph.Glyph);
            var ligatures = rule.Slice(rule.U16(10));
            if (found < 0 || found >= ligatures.U16(0)) return NotApplied;
            var ligature = ligatures.Slice(ligatures.U16(2 + 2 * found));
            var parts = ligature.U16(0);
            if (parts == 0) return NotApplied;

            // Use the letter the accent was typed after, or the last letter if that is unknown.
            var mark = Buffer[index];
            var isKnown = glyph.LigatureId != 0 && glyph.LigatureId == mark.LigatureId && mark.LigatureComponent > 0;
            var part = isKnown ? Math.Min(parts, mark.LigatureComponent) - 1 : parts - 1;
            return Attach(rule, index, covered, ligature, part, i);
        }
        return NotApplied;
    }

    private int AttachToAccent(Lookup lookup, FontData rule, int index, int covered)
    {
        var mark = Buffer[index];
        for (var i = index - 1; i >= 0; i--)
        {
            Buffer.Spend();
            var glyph = Buffer[i];
            if (glyph.IsInvisible || !lookup.Sees(glyph, Definitions, marksOnlyFilter: true)) continue;
            if (glyph.Class != GlyphClass.Mark) return NotApplied;
            var sameLetter = mark.LigatureId == glyph.LigatureId
                ? mark.LigatureId == 0 || mark.LigatureComponent == glyph.LigatureComponent
                : (mark.LigatureId > 0 && mark.LigatureComponent == 0) || (glyph.LigatureId > 0 && glyph.LigatureComponent == 0);
            if (!sameLetter) return NotApplied;
            var found = Coverage.Find(rule.Slice(rule.U16(4)), glyph.Glyph);
            return found < 0 ? NotApplied : Attach(rule, index, covered, rule.Slice(rule.U16(10)), found, i);
        }
        return NotApplied;
    }

    /// <summary>Places an accent so that its anchor point meets the anchor point of the glyph it sits on.</summary>
    private int Attach(FontData rule, int index, int covered, FontData targets, int targetRow, int target)
    {
        int classCount = rule.U16(6);
        var marks = rule.Slice(rule.U16(8));
        if (covered >= marks.U16(0) || targetRow >= targets.U16(0)) return NotApplied;
        var markClass = marks.U16(2 + 4 * covered);
        if (markClass >= classCount) return NotApplied;
        var targetAnchor = targets.U16(2 + 2 * (targetRow * classCount + markClass));
        if (targetAnchor == 0) return NotApplied;

        var mark = Buffer[index];
        var markAnchor = marks.U16(2 + 4 * covered + 2);
        mark.OffsetX = targets.I16(targetAnchor + 2) - marks.I16(markAnchor + 2);
        mark.OffsetY = targets.I16(targetAnchor + 4) - marks.I16(markAnchor + 4);
        mark.AttachedTo = index - target;
        return index + 1;
    }

    // A value record holds one number for each bit that is set in its format.
    private static int SizeOf(int format) => 2 * BitOperations.PopCount((uint)format & 0xFF);

    private static void Move(ShapingGlyph glyph, FontData data, int offset, int format)
    {
        if ((format & 1) != 0) glyph.OffsetX += Next();
        if ((format & 2) != 0) glyph.OffsetY += Next();
        if ((format & 4) != 0) glyph.AdvanceX += Next();

        int Next()
        {
            offset += 2;
            return data.I16(offset - 2);
        }
    }
}
