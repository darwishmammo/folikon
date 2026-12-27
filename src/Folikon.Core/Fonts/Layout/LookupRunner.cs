namespace Folikon.Core.Fonts.Layout;

/// <summary>How a rule describes a glyph: by its number, by its class, or by a set it belongs to.</summary>
internal readonly struct GlyphMatcher(GlyphMatcher.Kind kind, FontData table)
{
    public enum Kind { Any, Glyph, Class, Coverage }

    public bool IsAny => kind == Kind.Any;

    public bool Matches(int value, ushort glyph) => kind switch
    {
        Kind.Any => true,
        Kind.Glyph => value == glyph,
        Kind.Class => ClassDefinition.Get(table, glyph) == value,
        _ => Coverage.Find(table.Slice(value), glyph) >= 0,
    };
}

/// <summary>
/// Applies lookups to a glyph buffer. This class does what substitution and positioning share:
/// walking the text, skipping glyphs a lookup ignores, and matching rules that look at neighbours.
/// Where the OpenType specification leaves room, the behaviour follows HarfBuzz.
/// </summary>
internal abstract class LookupRunner(LayoutTable table, GlyphDefinitions definitions, GlyphBuffer buffer, bool ignoresNonJoiners)
{
    protected const int NotApplied = -1;
    private const int MaxContextLength = 64;
    private const int MaxDepth = 64;

    protected GlyphBuffer Buffer => buffer;
    protected GlyphDefinitions Definitions => definitions;

    public void Run(int[] lookups)
    {
        foreach (var number in lookups)
        {
            buffer.Spend();
            if (table.GetLookup(number) is not { } lookup) continue;
            for (var i = 0; i < buffer.Count;)
            {
                var glyph = buffer[i];
                var next = lookup.CanStartWith(glyph.Glyph) && lookup.Sees(glyph, definitions) ? Apply(lookup, i, 0) : NotApplied;
                i = next == NotApplied ? i + 1 : next;
            }
        }
    }

    /// <summary>Tries one rule table at a position. Returns where to continue, or <see cref="NotApplied"/>.</summary>
    protected abstract int ApplyRule(Lookup lookup, FontData rule, int index);

    private int Apply(Lookup lookup, int index, int depth)
    {
        foreach (var subtable in lookup.Subtables)
        {
            buffer.Spend();
            var next = lookup.IsContext ? ApplyContext(lookup, subtable, index, depth)
                : lookup.IsChainedContext ? ApplyChainedContext(lookup, subtable, index, depth)
                : ApplyRule(lookup, subtable, index);
            if (next != NotApplied) return next;
        }
        return NotApplied;
    }

    /// <summary>
    /// Finds the next glyph the lookup sees, walking forwards (step 1) or backwards (step -1).
    /// Returns its index if it matches, or -1.
    /// </summary>
    protected int FindMatch(Lookup lookup, int start, int step, in GlyphMatcher matcher, int value, bool isNeighbour)
    {
        for (var i = start; i >= 0 && i < buffer.Count; i += step)
        {
            buffer.Spend();
            var glyph = buffer[i];
            if (!lookup.Sees(glyph, definitions)) continue;
            var mayBeSkipped = glyph.IsInvisible && (ignoresNonJoiners || isNeighbour || !glyph.IsNonJoiner);
            if (matcher.IsAny ? !mayBeSkipped : matcher.Matches(value, glyph.Glyph)) return i;
            if (!mayBeSkipped) return -1;
        }
        return -1;
    }

    /// <summary>Matches the glyphs a rule consumes. The first one, at index, is known to match already.</summary>
    protected bool MatchInput(Lookup lookup, int index, in GlyphMatcher matcher, FontData rule, int valuesAt, int count, Span<int> positions)
    {
        if (count is 0 or > MaxContextLength) return false;
        positions[0] = index;
        var first = buffer[index];
        for (var i = 1; i < count; i++)
        {
            var match = FindMatch(lookup, positions[i - 1] + 1, 1, matcher, rule.U16(valuesAt + 2 * (i - 1)), isNeighbour: false);
            if (match < 0) return false;
            positions[i] = match;

            // Accents on different parts of an earlier ligature must not be joined.
            var glyph = buffer[match];
            if (first.LigatureId != 0 && first.LigatureComponent != 0)
            {
                if (first.LigatureId != glyph.LigatureId || first.LigatureComponent != glyph.LigatureComponent) return false;
            }
            else if (glyph.LigatureId != 0 && glyph.LigatureComponent != 0 && glyph.LigatureId != first.LigatureId) return false;
        }
        return true;
    }

    private bool MatchNeighbours(Lookup lookup, int start, int step, in GlyphMatcher matcher, FontData rule, int valuesAt, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var match = FindMatch(lookup, start, step, matcher, rule.U16(valuesAt + 2 * i), isNeighbour: true);
            if (match < 0) return false;
            start = match + step;
        }
        return true;
    }

    private int ApplyContext(Lookup lookup, FontData subtable, int index, int depth)
    {
        var glyph = buffer[index].Glyph;
        switch (subtable.U16(0))
        {
            case 1:
                return TryRules(6, Coverage.Find(subtable.Slice(subtable.U16(2)), glyph), subtable.U16(4), new(GlyphMatcher.Kind.Glyph, default));
            case 2:
                if (Coverage.Find(subtable.Slice(subtable.U16(2)), glyph) < 0) return NotApplied;
                var classes = subtable.Slice(subtable.U16(4));
                return TryRules(8, ClassDefinition.Get(classes, glyph), subtable.U16(6), new(GlyphMatcher.Kind.Class, classes));
            case 3:
                if (Coverage.Find(subtable.Slice(subtable.U16(6)), glyph) < 0) return NotApplied;
                return TryRule(subtable, subtable.U16(2), subtable.U16(4), 8, new(GlyphMatcher.Kind.Coverage, subtable));
            default:
                return NotApplied;
        }

        int TryRules(int setsAt, int set, int setCount, GlyphMatcher matcher)
        {
            if (set < 0 || set >= setCount || subtable.U16(setsAt + 2 * set) is 0) return NotApplied;
            var rules = subtable.Slice(subtable.U16(setsAt + 2 * set));
            var count = rules.U16(0);
            for (var i = 0; i < count; i++)
            {
                buffer.Spend();
                var rule = rules.Slice(rules.U16(2 + 2 * i));
                var next = TryRule(rule, rule.U16(0), rule.U16(2), 4, matcher);
                if (next != NotApplied) return next;
            }
            return NotApplied;
        }

        int TryRule(FontData rule, int count, int actionCount, int valuesAt, GlyphMatcher matcher)
        {
            Span<int> positions = stackalloc int[MaxContextLength];
            return MatchInput(lookup, index, matcher, rule, valuesAt, count, positions)
                ? ApplyActions(rule, valuesAt + 2 * (count - 1), actionCount, positions, count, depth)
                : NotApplied;
        }
    }

    private int ApplyChainedContext(Lookup lookup, FontData subtable, int index, int depth)
    {
        var glyph = buffer[index].Glyph;
        switch (subtable.U16(0))
        {
            case 1:
                var byGlyph = new GlyphMatcher(GlyphMatcher.Kind.Glyph, default);
                return TryRules(6, Coverage.Find(subtable.Slice(subtable.U16(2)), glyph), subtable.U16(4), byGlyph, byGlyph, byGlyph);
            case 2:
                if (Coverage.Find(subtable.Slice(subtable.U16(2)), glyph) < 0) return NotApplied;
                var inputClasses = subtable.Slice(subtable.U16(6));
                return TryRules(12, ClassDefinition.Get(inputClasses, glyph), subtable.U16(10),
                    new(GlyphMatcher.Kind.Class, subtable.Slice(subtable.U16(4))),
                    new(GlyphMatcher.Kind.Class, inputClasses),
                    new(GlyphMatcher.Kind.Class, subtable.Slice(subtable.U16(8))));
            case 3:
                var inputAt = 4 + 2 * subtable.U16(2);
                if (Coverage.Find(subtable.Slice(subtable.U16(inputAt + 2)), glyph) < 0) return NotApplied;
                var bySet = new GlyphMatcher(GlyphMatcher.Kind.Coverage, subtable);
                return TryRule(subtable, 2, firstIsListed: true, bySet, bySet, bySet);
            default:
                return NotApplied;
        }

        int TryRules(int setsAt, int set, int setCount, GlyphMatcher before, GlyphMatcher input, GlyphMatcher after)
        {
            if (set < 0 || set >= setCount || subtable.U16(setsAt + 2 * set) is 0) return NotApplied;
            var rules = subtable.Slice(subtable.U16(setsAt + 2 * set));
            var count = rules.U16(0);
            for (var i = 0; i < count; i++)
            {
                buffer.Spend();
                var next = TryRule(rules.Slice(rules.U16(2 + 2 * i)), 0, firstIsListed: false, before, input, after);
                if (next != NotApplied) return next;
            }
            return NotApplied;
        }

        int TryRule(FontData rule, int at, bool firstIsListed, GlyphMatcher before, GlyphMatcher input, GlyphMatcher after)
        {
            int beforeCount = rule.U16(at), beforeAt = at + 2;
            var inputCountAt = beforeAt + 2 * beforeCount;
            int inputCount = rule.U16(inputCountAt), inputAt = inputCountAt + (firstIsListed ? 4 : 2);
            if (inputCount == 0) return NotApplied;
            var afterCountAt = inputAt + 2 * (inputCount - 1);
            int afterCount = rule.U16(afterCountAt), afterAt = afterCountAt + 2;
            var actionCountAt = afterAt + 2 * afterCount;

            Span<int> positions = stackalloc int[MaxContextLength];
            return MatchInput(lookup, index, input, rule, inputAt, inputCount, positions)
                && MatchNeighbours(lookup, index - 1, -1, before, rule, beforeAt, beforeCount)
                && MatchNeighbours(lookup, positions[inputCount - 1] + 1, 1, after, rule, afterAt, afterCount)
                ? ApplyActions(rule, actionCountAt + 2, rule.U16(actionCountAt), positions, inputCount, depth)
                : NotApplied;
        }
    }

    /// <summary>Applies other lookups at the matched positions, and keeps those positions right if glyphs come or go.</summary>
    private int ApplyActions(FontData rule, int actionsAt, int actionCount, Span<int> positions, int count, int depth)
    {
        var end = positions[count - 1] + 1;
        for (var action = 0; action < actionCount; action++)
        {
            buffer.Spend();
            int which = rule.U16(actionsAt + 4 * action), lookupNumber = rule.U16(actionsAt + 4 * action + 2);
            var before = buffer.Count;
            if (which >= count || positions[which] >= before || depth >= MaxDepth) continue;
            if (table.GetLookup(lookupNumber) is not { } lookup || Apply(lookup, positions[which], depth + 1) == NotApplied) continue;

            var change = buffer.Count - before;
            if (change == 0) continue;
            end += change;
            if (end < positions[which])
            {
                change += positions[which] - end;
                end = positions[which];
            }
            var next = which + 1;
            if (change > 0)
            {
                if (change + count > MaxContextLength) break;
            }
            else
            {
                change = Math.Max(change, next - count);
                next -= change;
            }
            positions[next..count].CopyTo(positions[(next + change)..]);
            next += change;
            count += change;
            for (var i = which + 1; i < next; i++) positions[i] = positions[i - 1] + 1;
            for (; next < count; next++) positions[next] += change;
        }
        return end;
    }
}
