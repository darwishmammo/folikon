using System.Buffers;
using System.Globalization;
using System.Text;
using Folikon.Core.Fonts;

namespace Folikon.Core.Text;

/// <summary>A font and the fonts to use for characters it lacks, in order of preference.</summary>
internal sealed record FontSet(FontFace Primary, params IReadOnlyList<FontFace> Fallbacks)
{
    public IEnumerable<FontFace> All => Fallbacks.Prepend(Primary);
}

internal enum MissingCharacterPolicy
{
    /// <summary>Stop with a <see cref="MissingCharacterException"/>, so that a faulty document never goes out unnoticed.</summary>
    Fail,

    /// <summary>Show a visible replacement symbol and report a <see cref="Diagnostic"/>.</summary>
    Substitute,
}

/// <summary>Splits a line of text by font and script, and shapes each part. Use one instance per document.</summary>
internal sealed class TextPreparer(ITextShaper shaper, FontSet fonts, MissingCharacterPolicy policy, Action<Diagnostic> report, HashSet<int>? reported = null)
{
    private const string MissingCharacterCode = "FOL001";
    private const int QuoteLength = 40;

    /// <summary>Characters that were reported. Several instances for the same document can share this.</summary>
    private readonly HashSet<int> _reported = reported ?? [];

    /// <summary>Part of the text that one font can show. Without a font, it cannot be shown at all.</summary>
    private readonly record struct Part(int Start, int End, FontFace? Font, TextScript Script);

    public IReadOnlyList<ShapedRun> Prepare(string text, string language)
    {
        RejectControlCharacters(text);
        var runs = new List<ShapedRun>(1);
        if (text.Length == 0) return runs;
        var part = FirstPart(text, 0, language);
        while (part.End < text.Length)
        {
            var next = FirstPart(text, part.End, language);
            if (Joins(part, next.Font, next.Script)) part = part with { End = next.End, Script = next.Script == TextScript.Common ? part.Script : next.Script };
            else
            {
                runs.Add(Shape(part));
                part = next;
            }
        }
        runs.Add(Shape(part));
        return runs;

        ShapedRun Shape(Part whole)
        {
            var content = whole.Start == 0 && whole.End == text.Length ? text : text[whole.Start..whole.End];
            return whole.Font is { } font ? shaper.Shape(content, font, language, TextDirection.LeftToRight) : Substitute(content);
        }
    }

    /// <summary>One character as a reader sees it, such as a letter with its accents.</summary>
    private Part FirstPart(string text, int start, string language)
    {
        // Two characters of ASCII never belong together. The only exception is a line break, which is not allowed here.
        var isPlain = char.IsAscii(text[start]) && (start + 1 == text.Length || char.IsAscii(text[start + 1]));
        var end = start + (isPlain ? 1 : StringInfo.GetNextTextElementLength(text, start));
        var element = text.AsSpan(start..end);
        var script = ScriptOf(element);
        var font = script == TextScript.Unsupported ? null : FindFont(element, language);
        if (font is null) HandleMissing(text, start, element.ToString(), script);
        return new(start, end, font, script);
    }

    private FontFace? FindFont(ReadOnlySpan<char> element, string language)
    {
        // Nearly always the first one has it.
        if (CanShow(fonts.Primary, element, language)) return fonts.Primary;
        foreach (var font in fonts.Fallbacks)
            if (CanShow(font, element, language)) return font;
        return null;
    }

    private static bool Joins(Part previous, FontFace? font, TextScript script) => ReferenceEquals(previous.Font, font)
        && (font is null || script == previous.Script || script == TextScript.Common || previous.Script == TextScript.Common);

    private static TextScript ScriptOf(ReadOnlySpan<char> element)
    {
        foreach (var rune in element.EnumerateRunes())
        {
            var script = ScriptClassifier.Classify(rune);
            if (script != TextScript.Common) return script;
        }
        return TextScript.Common;
    }

    private bool CanShow(FontFace font, ReadOnlySpan<char> element, string language)
    {
        var hasAll = true;
        foreach (var rune in element.EnumerateRunes())
            hasAll &= font.GetGlyph(rune.Value) != 0 || ScriptClassifier.IsIgnorable(rune);
        // The shaper knows more ways to show a character, such as building an accented letter from parts.
        return hasAll || Array.TrueForAll(shaper.Shape(element.ToString(), font, language, TextDirection.LeftToRight).Glyphs, g => g.GlyphId != 0);
    }

    private void HandleMissing(string text, int position, string element, TextScript script)
    {
        var runes = element.EnumerateRunes().ToList();
        var rune = runes.FirstOrDefault(r => script == TextScript.Unsupported
            ? ScriptClassifier.Classify(r) == TextScript.Unsupported
            : fonts.All.All(f => f.GetGlyph(r.Value) == 0), runes[0]);
        var problem = script == TextScript.Unsupported
            ? $"Folikon cannot show {Name(rune)} at position {position} in {Quote(text, position)}. Its writing system is not supported in this version, which covers Latin, Greek and Cyrillic."
            : $"The font '{fonts.Primary.FamilyName}' has no glyph for {Name(rune)} at position {position} in {Quote(text, position)}. Add a fallback font that contains it.";
        if (policy == MissingCharacterPolicy.Fail) throw new MissingCharacterException(problem);
        if (_reported.Add(rune.Value)) report(new(MissingCharacterCode, problem));
    }

    /// <summary>Shows a replacement symbol for each character, while the run keeps the original text.</summary>
    private ShapedRun Substitute(string text)
    {
        var (font, symbol) = fonts.All.Select(f => (Font: f, Glyph: f.GetGlyph(Rune.ReplacementChar.Value))).FirstOrDefault(f => f.Glyph != 0);
        font ??= fonts.Primary;
        if (symbol == 0) symbol = font.GetGlyph('?');
        if (symbol == 0)
            throw new MissingCharacterException($"The font '{font.FamilyName}' cannot show {Quote(text, 0)}, and it has no replacement symbol either. Add a fallback font with ordinary text characters.");

        var glyphs = new List<ShapedGlyph>();
        for (var i = 0; i < text.Length; i += StringInfo.GetNextTextElementLength(text, i))
            glyphs.Add(new(symbol, i, font.GetAdvance(symbol), 0, 0));
        return new(font, text, [.. glyphs]);
    }

    private static void RejectControlCharacters(string text)
    {
        var first = text.AsSpan().IndexOfAnyExceptInRange(' ', '~');
        for (var i = first < 0 ? text.Length : first; i < text.Length; i++)
        {
            if (Rune.DecodeFromUtf16(text.AsSpan(i), out var rune, out var length) != OperationStatus.Done)
                throw new DocumentException($"The text has half of a two-part character (U+{(int)text[i]:X4}) at position {i} in {Quote(text, i)}. It was probably cut in the middle, for example by Substring.");
            var problem = rune.Value switch
            {
                '\t' => "a tab",
                '\n' or '\r' or 0x85 or 0x2028 or 0x2029 => "a line break",
                < ' ' or (>= 0x7F and < 0xA0) => $"the control character U+{rune.Value:X4}",
                _ => null,
            };
            if (problem is not null)
                throw new DocumentException($"The text has {problem} at position {i} in {Quote(text, i)}, which cannot be drawn. Split the text into lines and remove control characters first.");
            i += length - 1;
        }
    }

    private static string Name(Rune rune) => $"'{rune}' (U+{rune.Value:X4})";

    /// <summary>The text around a position, short enough for an error message.</summary>
    private static string Quote(string text, int position)
    {
        var start = text.Length <= QuoteLength ? 0 : Math.Clamp(position - QuoteLength / 2, 0, text.Length - QuoteLength);
        var end = Math.Min(text.Length, start + QuoteLength);
        // Do not cut a two-part character in half.
        if (start > 0 && char.IsLowSurrogate(text[start]) && start < position) start++;
        if (end < text.Length && char.IsHighSurrogate(text[end - 1]) && end - 1 > position) end--;
        var quoted = string.Concat(text[start..end].Select(c => char.IsControl(c) ? ' ' : c));
        return $"\"{(start > 0 ? "…" : "")}{quoted}{(end < text.Length ? "…" : "")}\"";
    }
}
