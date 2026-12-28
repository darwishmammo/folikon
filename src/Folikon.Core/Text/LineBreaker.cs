using System.Text;
using static Folikon.Core.Text.LineBreaker.Class;

namespace Folikon.Core.Text;

/// <summary>Whether a line may or must end at a place.</summary>
internal enum LineBreak : byte { No, Allowed, Required }

/// <summary>
/// Finds the places where lines may end, by the rules of Unicode Standard Annex #14 for Unicode 17.
/// The numbers in the comments are the numbers of its rules.
/// </summary>
internal static class LineBreaker
{
    /// <summary>Line breaking classes. The numbers match the generated table in <see cref="UnicodeData"/>.</summary>
    internal enum Class : byte
    {
        AL, AK, AP, AS, B2, BA, BB, BK, CB, CL, CM, CP, CR, EB, EM, EX, GL, H2, H3, HH, HL, HY, ID, IN, IS,
        JL, JT, JV, LF, NL, NS, NU, OP, PO, PR, QU, RI, SP, SY, VF, VI, WJ, ZW, ZWJ,

        /// <summary>Not a character: the start or end of the text.</summary>
        Edge,
    }

    private const int ClassBits = 0xFF, EastAsianFlag = 0x100, InitialQuoteFlag = 0x200, FinalQuoteFlag = 0x400, UnassignedPictographFlag = 0x800;

    /// <summary>A character with the accents that follow it (9).</summary>
    private readonly record struct Unit(int Value, int End, bool EndsWithJoiner, bool IsDottedCircle)
    {
        public Class Class => (Class)(Value & ClassBits);
        public bool IsEastAsian => (Value & EastAsianFlag) != 0;
        public bool IsInitialQuote => (Value & InitialQuoteFlag) != 0;
        public bool IsFinalQuote => (Value & FinalQuoteFlag) != 0;
        public bool IsUnassignedPictograph => (Value & UnassignedPictographFlag) != 0;

        /// <summary>A letter of the Brahmic scripts, or the circle that stands for one.</summary>
        public bool IsAksara => IsDottedCircle || Class is AK or AS;
    }

    private static readonly Unit Edge = new((int)Class.Edge, 0, false, false);

    /// <summary>The values of the most frequent characters, so that not each of them has to be searched for.</summary>
    private static readonly int[] s_ascii = [.. Enumerable.Range(0, 128).Select(ValueOf)];

    /// <summary>Entry i says whether a line may or must end after the UTF-16 unit i. It always must at the end (3).</summary>
    public static LineBreak[] Find(string text)
    {
        var result = new LineBreak[text.Length];
        var units = Split(text);
        var state = new State();
        for (var i = 0; i < units.Count - 1; i++)
        {
            state.Pass(units, i);
            result[units[i].End - 1] = Decide(units, i, state);
        }
        if (result.Length > 0) result[^1] = LineBreak.Required;
        return result;
    }

    private static int ValueOf(int codePoint) => ScriptClassifier.FindRange(UnicodeData.LineBreaks, 3, codePoint) is >= 0 and var row ? UnicodeData.LineBreaks[row + 2] : 0;

    private static List<Unit> Split(string text)
    {
        const int dottedCircle = 0x25CC;
        var units = new List<Unit>(text.Length);
        var position = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            position += rune.Utf16SequenceLength;
            var value = rune.IsAscii ? s_ascii[rune.Value] : ValueOf(rune.Value);
            if ((Class)(value & ClassBits) is CM or ZWJ)
            {
                var isJoiner = (Class)(value & ClassBits) == ZWJ;
                if (units.Count > 0 && units[^1].Class is not (BK or CR or LF or NL or SP or ZW))
                {
                    units[^1] = units[^1] with { End = position, EndsWithJoiner = isJoiner };
                    continue;
                }
                value = (int)AL; // 10
                units.Add(new(value, position, isJoiner, false));
                continue;
            }
            units.Add(new(value, position, false, rune.Value == dottedCircle));
        }
        return units;
    }

    /// <summary>What has to be remembered about the units before the current place, so that no rule has to look back.</summary>
    private sealed class State
    {
        /// <summary>The last unit that is not a space, and the one before it.</summary>
        public Unit BeforeSpaces { get; private set; } = Edge;

        /// <inheritdoc cref="BeforeSpaces"/>
        public Unit BeforeThat { get; private set; } = Edge;

        /// <summary>The text up to here ends with a number such as 1.234 or 1/2.</summary>
        public bool EndsNumber { get; private set; }

        /// <summary>The same, with a closing bracket after the number.</summary>
        public bool EndsNumberInBrackets { get; private set; }

        /// <summary>The first of two characters that form a flag ends here.</summary>
        public bool IsHalfFlag { get; private set; }

        public void Pass(List<Unit> units, int i)
        {
            var unit = units[i];
            if (unit.Class != SP) (BeforeThat, BeforeSpaces) = (i > 0 ? units[i - 1] : Edge, unit);
            EndsNumberInBrackets = EndsNumber && unit.Class is CL or CP;
            EndsNumber = unit.Class == NU || EndsNumber && unit.Class is SY or IS;
            IsHalfFlag = unit.Class == RI && !IsHalfFlag;
        }
    }

    private static LineBreak Decide(List<Unit> units, int i, State state)
    {
        Unit At(int index) => index >= 0 && index < units.Count ? units[index] : Edge;
        Unit before = At(i - 1), last = units[i], next = units[i + 1], then = At(i + 2);
        Class a = last.Class, b = next.Class;

        if (a is BK or LF or NL || a == CR && b != LF) return LineBreak.Required; // 4, 5
        if (b is BK or CR or LF or NL or SP or ZW) return LineBreak.No; // 5, 6, 7
        if (state.BeforeSpaces.Class == ZW) return LineBreak.Allowed; // 8
        if (last.EndsWithJoiner || a is WJ or GL || b == WJ) return LineBreak.No; // 8a, 11, 12
        if (b == GL && a is not (SP or BA or HY or HH)) return LineBreak.No; // 12a
        if (b is CL or CP or EX or SY || state.BeforeSpaces.Class == OP) return LineBreak.No; // 13, 14
        if (state.BeforeSpaces.IsInitialQuote && state.BeforeThat.Class is Class.Edge or BK or CR or LF or NL or OP or QU or GL or SP or ZW)
            return LineBreak.No; // 15a
        if (next.IsFinalQuote && then.Class is Class.Edge or SP or GL or WJ or CL or QU or CP or EX or IS or SY or BK or CR or LF or NL or ZW)
            return LineBreak.No; // 15b
        if (b == IS) return a == SP && then.Class == NU ? LineBreak.Allowed : LineBreak.No; // 15c, 15d
        if (b == NS && state.BeforeSpaces.Class is CL or CP) return LineBreak.No; // 16
        if (b == B2 && state.BeforeSpaces.Class == B2) return LineBreak.No; // 17
        if (a == SP) return LineBreak.Allowed; // 18

        if (b == QU && (!next.IsInitialQuote || !last.IsEastAsian || !then.IsEastAsian)) return LineBreak.No; // 19, 19a
        if (a == QU && (!last.IsFinalQuote || !next.IsEastAsian || !before.IsEastAsian)) return LineBreak.No; // 19, 19a
        if (a == CB || b == CB) return LineBreak.Allowed; // 20
        if (a is HY or HH && b is AL or HL && before.Class is Class.Edge or BK or CR or LF or NL or SP or ZW or CB or GL) return LineBreak.No; // 20a
        if (b is BA or HH or HY or NS || a == BB) return LineBreak.No; // 21
        if (a is HY or HH && before.Class == HL && b != HL) return LineBreak.No; // 21a
        if (a == SY && b == HL || b == IN) return LineBreak.No; // 21b, 22

        return JoinsNumber(last, next, then, At(i + 3), state) || JoinsLetters(before, last, next, then, state) ? LineBreak.No : LineBreak.Allowed; // 31
    }

    private static bool JoinsNumber(Unit last, Unit next, Unit then, Unit afterThat, State state)
    {
        Class a = last.Class, b = next.Class;
        if (a is AL or HL && b == NU || a == NU && b is AL or HL) return true; // 23
        if (a == PR && b is ID or EB or EM || a is ID or EB or EM && b == PO) return true; // 23a
        if (a is PR or PO && b is AL or HL || a is AL or HL && b is PR or PO) return true; // 24
        if (b is PO or PR && (state.EndsNumber || state.EndsNumberInBrackets)) return true; // 25
        if (a is PO or PR && b == OP && (then.Class == NU || then.Class == IS && afterThat.Class == NU)) return true;
        return b == NU && (a is PO or PR or HY or IS || state.EndsNumber);
    }

    private static bool JoinsLetters(Unit before, Unit last, Unit next, Unit then, State state)
    {
        Class a = last.Class, b = next.Class;
        return (a, b) switch
        {
            (JL, JL or JV or H2 or H3) or (JV or H2, JV or JT) or (JT or H3, JT) => true, // 26
            (JL or JV or JT or H2 or H3, PO) or (PR, JL or JV or JT or H2 or H3) => true, // 27
            (AL or HL, AL or HL) => true, // 28
            (IS, AL or HL) => true, // 29
            (AL or HL or NU, OP) => !next.IsEastAsian, // 30
            (CP, AL or HL or NU) => !last.IsEastAsian, // 30
            (RI, RI) => state.IsHalfFlag, // 30a
            (_, EM) when a == EB || last.IsUnassignedPictograph => true, // 30b
            _ => false,
        } || JoinsSyllable(before, last, next, then);
    }

    /// <summary>Letters of the Brahmic scripts form syllables that are not divided (28a).</summary>
    private static bool JoinsSyllable(Unit before, Unit last, Unit next, Unit then) =>
        last.Class == AP && next.IsAksara
        || last.IsAksara && next.Class is VF or VI
        || last.Class == VI && before.IsAksara && (next.IsDottedCircle || next.Class == AK)
        || last.IsAksara && next.IsAksara && then.Class == VF;
}
