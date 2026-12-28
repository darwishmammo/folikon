using System.Text;
using Folikon.Core.Fonts;
using Folikon.Core.Fonts.Layout;

namespace Folikon.Core.Text;

/// <summary>Shapes Latin, Greek and Cyrillic text with the layout rules in the font.</summary>
internal sealed class OpenTypeShaper : ITextShaper
{
    public ShapedRun Shape(string text, FontFace font, string language, TextDirection direction)
    {
        if (direction != TextDirection.LeftToRight)
            throw new NotSupportedException("Right-to-left text is not supported in this version of Folikon.");

        try { return Shape(text, font, language); }
        catch (FontException e) { throw font.Name(e); }
    }

    private static ShapedRun Shape(string text, FontFace font, string language)
    {
        var script = TextScript.Common;
        foreach (var rune in text.EnumerateRunes())
        {
            script = ScriptClassifier.Classify(rune);
            if (script != TextScript.Common) break;
        }

        var buffer = new GlyphBuffer(CharacterMapper.Map(text, font));
        var layout = font.Layout;
        for (var i = 0; i < buffer.Count; i++) layout.Definitions.Classify(buffer[i]);
        layout.Substitute(buffer, script, language);
        layout.Position(buffer, script, language);

        for (var i = buffer.Count - 1; i >= 0; i--)
            if (buffer[i].IsInvisible) buffer.Remove(i);

        var glyphs = new ShapedGlyph[buffer.Count];
        for (var i = 0; i < glyphs.Length; i++)
        {
            var glyph = buffer[i];
            glyphs[i] = new(glyph.Glyph, glyph.Cluster, glyph.AdvanceX, glyph.OffsetX, glyph.OffsetY);
        }
        return new(font, text, glyphs);
    }
}

/// <summary>Finds the first glyph for each character, preferring ready-made accented letters over separate accents.</summary>
internal static class CharacterMapper
{
    public static List<ShapingGlyph> Map(string text, FontFace font)
    {
        var glyphs = new List<ShapingGlyph>(text.Length);
        // Letters and digits without accents become one glyph each.
        if (System.Text.Ascii.IsValid(text))
        {
            for (var i = 0; i < text.Length; i++) glyphs.Add(new() { CodePoint = text[i], Glyph = font.GetGlyph(text[i]), Cluster = i });
            return glyphs;
        }
        var letter = new List<ShapingGlyph>();
        var index = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            var isMark = ScriptClassifier.IsMark(rune.Value);
            if (!isMark || letter.Count == 0)
            {
                AddLetter(letter, font, glyphs);
                letter.Clear();
            }
            letter.Add(new ShapingGlyph
            {
                CodePoint = rune.Value,
                IsMarkCharacter = isMark,
                IsInvisible = ScriptClassifier.IsIgnorable(rune),
                // An accent belongs to the same unit of text as its letter.
                Cluster = letter.Count == 0 ? index : letter[0].Cluster,
            });
            index += rune.Utf16SequenceLength;
        }
        AddLetter(letter, font, glyphs);
        return glyphs;
    }

    /// <summary>Adds one letter and its accents.</summary>
    private static void AddLetter(List<ShapingGlyph> letter, FontFace font, List<ShapingGlyph> glyphs)
    {
        var start = glyphs.Count;
        foreach (var character in letter)
        {
            var glyph = font.GetGlyph(character.CodePoint);
            var keepWhole = letter.Count == 1 && glyph != 0;
            if (keepWhole || !Split(character, character.CodePoint, letter.Count == 1, font, glyphs))
            {
                character.Glyph = glyph != 0 ? glyph : FindSimilar(character, font);
                glyphs.Add(character);
            }
        }
        if (letter.Count > 1)
        {
            SortAccents(glyphs, start);
            JoinAccents(glyphs, start, font);
        }
    }

    /// <summary>Many fonts lack the special spaces and hyphens that forbid a line break. They look like the common ones.</summary>
    private static ushort FindSimilar(ShapingGlyph character, FontFace font)
    {
        switch (character.CodePoint)
        {
            case 0x00A0:
                return font.GetGlyph(' ');
            case 0x202F:
                character.IsNarrowSpace = true;
                return font.GetGlyph(' ');
            case 0x2011:
                return font.GetGlyph(0x2010) is > 0 and var hyphen ? hyphen : font.GetGlyph('-');
            default:
                return 0;
        }
    }

    /// <summary>Splits a character as far as needed, or as far as possible, into characters the font has.</summary>
    private static bool Split(ShapingGlyph source, int codePoint, bool asLittleAsPossible, FontFace font, List<ShapingGlyph> glyphs)
    {
        if (!Composition.TryDecompose(codePoint, out var first, out var second)) return false;
        if (second != 0 && font.GetGlyph(second) == 0) return false;

        var hasFirst = font.GetGlyph(first) != 0;
        if (!(asLittleAsPossible && hasFirst) && Split(source, first, asLittleAsPossible, font, glyphs)) Add(second);
        else if (hasFirst)
        {
            Add(first);
            Add(second);
        }
        else return false;
        return true;

        void Add(int part)
        {
            if (part == 0) return;
            glyphs.Add(new ShapingGlyph
            {
                CodePoint = part,
                Glyph = font.GetGlyph(part),
                Cluster = source.Cluster,
                IsMarkCharacter = ScriptClassifier.IsMark(part),
                IsInvisible = source.IsInvisible,
            });
        }
    }

    private static int ClassOf(ShapingGlyph glyph) => glyph.IsMarkCharacter ? Composition.CombiningClass(glyph.CodePoint) : 0;

    /// <summary>Puts accents in Unicode's standard order, keeping the order of accents of the same class.</summary>
    private static void SortAccents(List<ShapingGlyph> glyphs, int start)
    {
        for (var i = start + 1; i < glyphs.Count; i++)
        {
            var glyph = glyphs[i];
            var order = ClassOf(glyph);
            if (order == 0) continue;
            var target = i;
            while (target > start && ClassOf(glyphs[target - 1]) > order) target--;
            if (target == i) continue;
            glyphs.RemoveAt(i);
            glyphs.Insert(target, glyph);
        }
    }

    private static void JoinAccents(List<ShapingGlyph> glyphs, int start, FontFace font)
    {
        var letter = start;
        for (var i = start + 1; i < glyphs.Count;)
        {
            var isBlocked = i - 1 != letter && ClassOf(glyphs[i - 1]) >= ClassOf(glyphs[i]);
            if (glyphs[i].IsMarkCharacter && !isBlocked
                && Composition.TryCompose(glyphs[letter].CodePoint, glyphs[i].CodePoint, out var composed)
                && font.GetGlyph(composed) is > 0 and var glyph)
            {
                (glyphs[letter].CodePoint, glyphs[letter].Glyph) = (composed, glyph);
                glyphs[letter].IsMarkCharacter = ScriptClassifier.IsMark(composed);
                glyphs.RemoveAt(i);
                continue;
            }
            if (ClassOf(glyphs[i]) == 0) letter = i;
            i++;
        }
    }
}
