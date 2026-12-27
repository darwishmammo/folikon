namespace Folikon.Core.Fonts.Layout;

/// <summary>Applies 'GSUB' lookups, which replace glyphs: ligatures, local letter forms, dotless i before accents.</summary>
internal sealed class Substitution(LayoutTable table, GlyphDefinitions definitions, GlyphBuffer buffer)
    : LookupRunner(table, definitions, buffer, ignoresNonJoiners: false)
{
    protected override int ApplyRule(Lookup lookup, FontData rule, int index)
    {
        if (lookup.Type is not (1 or 2 or 4)) return NotApplied;
        var covered = Coverage.Find(rule.Slice(rule.U16(2)), Buffer[index].Glyph);
        if (covered < 0) return NotApplied;
        return lookup.Type switch
        {
            1 => ReplaceOne(rule, index, covered),
            2 => ReplaceWithSeveral(rule, index, covered),
            _ => Join(lookup, rule, index, covered),
        };
    }

    private int ReplaceOne(FontData rule, int index, int covered)
    {
        var glyph = Buffer[index];
        switch (rule.U16(0))
        {
            case 1: glyph.Glyph = (ushort)(glyph.Glyph + rule.U16(4)); break;
            case 2 when covered < rule.U16(4): glyph.Glyph = rule.U16(6 + 2 * covered); break;
            default: return NotApplied;
        }
        Definitions.Update(glyph, GlyphClass.None);
        return index + 1;
    }

    private int ReplaceWithSeveral(FontData rule, int index, int covered)
    {
        if (rule.U16(0) != 1 || covered >= rule.U16(4)) return NotApplied;
        var sequence = rule.Slice(rule.U16(6 + 2 * covered));
        var count = sequence.U16(0);
        if (count == 0)
        {
            Buffer.Remove(index);
            return index;
        }
        var first = Buffer[index];
        var guess = count > 1 && first.Class == GlyphClass.Ligature ? GlyphClass.Base : GlyphClass.None;
        for (var i = 0; i < count; i++)
        {
            var glyph = first;
            if (i > 0)
            {
                glyph = new ShapingGlyph
                {
                    CodePoint = first.CodePoint,
                    Cluster = first.Cluster,
                    IsMarkCharacter = first.IsMarkCharacter,
                    IsInvisible = first.IsInvisible,
                    Class = first.Class,
                    LigatureId = first.LigatureId,
                    LigatureComponent = first.LigatureComponent,
                };
                Buffer.InsertAfter(index + i - 1, glyph);
            }
            glyph.Glyph = sequence.U16(2 + 2 * i);
            if (count > 1)
            {
                glyph.IsMultiplied = true;
                if (glyph.LigatureId == 0) glyph.LigatureComponent = i;
            }
            Definitions.Update(glyph, guess);
        }
        return index + count;
    }

    private int Join(Lookup lookup, FontData rule, int index, int covered)
    {
        if (rule.U16(0) != 1 || covered >= rule.U16(4)) return NotApplied;
        var ligatures = rule.Slice(rule.U16(6 + 2 * covered));
        var ligatureCount = ligatures.U16(0);
        Span<int> positions = stackalloc int[64];
        for (var i = 0; i < ligatureCount; i++)
        {
            Buffer.Spend();
            var ligature = ligatures.Slice(ligatures.U16(2 + 2 * i));
            var count = ligature.U16(2);
            if (!MatchInput(lookup, index, new(GlyphMatcher.Kind.Glyph, default), ligature, 4, count, positions)) continue;
            return Join(positions[..count], ligature.U16(0));
        }
        return NotApplied;
    }

    private int Join(ReadOnlySpan<int> parts, ushort ligature)
    {
        var first = Buffer[parts[0]];
        if (parts.Length == 1)
        {
            first.Glyph = ligature;
            Definitions.Update(first, GlyphClass.None);
            return parts[0] + 1;
        }

        // A letter joined with its accents stays a letter, and joined accents stay an accent.
        var othersAreMarks = true;
        var totalSize = 0;
        for (var i = 0; i < parts.Length; i++)
        {
            totalSize += Buffer[parts[i]].ComponentCount;
            if (i > 0) othersAreMarks &= Buffer[parts[i]].Class == GlyphClass.Mark;
        }
        var isAccentLigature = othersAreMarks && first.Class == GlyphClass.Mark;
        var isLigature = !(othersAreMarks && first.Class is GlyphClass.Base or GlyphClass.Mark);
        var id = isLigature ? Buffer.NewLigatureId() : 0;

        Buffer.MergeClusters(parts[0], parts[^1] + 1);

        int lastId = first.LigatureId, lastSize = first.ComponentCount, sizeSoFar = lastSize;
        if (isLigature) (first.LigatureId, first.LigatureComponent, first.LigatureSize) = (id, 0, totalSize);
        first.Glyph = ligature;
        first.IsMultiplied = false;
        Definitions.Update(first, isLigature ? GlyphClass.Ligature : GlyphClass.None);

        // Accents between the joined letters remember which letter they belong to.
        var position = parts[0] + 1;
        var removed = 0;
        for (var i = 1; i < parts.Length; i++)
        {
            for (; position < parts[i] - removed; position++)
                if (isLigature) Reassign(Buffer[position]);
            var part = Buffer[position];
            (lastId, lastSize) = (part.LigatureId, part.ComponentCount);
            sizeSoFar += lastSize;
            Buffer.RemoveMerged(position);
            removed++;
        }
        if (!isAccentLigature && lastId != 0)
        {
            for (var i = position; i < Buffer.Count && Buffer[i].LigatureId == lastId && Buffer[i].LigatureComponent != 0; i++)
                Reassign(Buffer[i]);
        }
        return position;

        void Reassign(ShapingGlyph mark)
        {
            Buffer.Spend();
            var component = mark.LigatureComponent == 0 ? lastSize : mark.LigatureComponent;
            mark.LigatureComponent = sizeSoFar - lastSize + Math.Min(component, lastSize);
            mark.LigatureId = id;
            mark.LigatureSize = 0;
        }
    }
}
