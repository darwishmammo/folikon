using Folikon.Core;
using Folikon.Core.Text;
using Folikon.Layout.Text;

namespace Folikon.Layout;

/// <summary>What all blocks of a document share while it is laid out. Used by one thread.</summary>
/// <param name="fallbacks">Fonts for characters that the font of a text lacks. The built-in font is always the last one.</param>
/// <param name="policy">What to do if no font has a character.</param>
/// <param name="report">Receives warnings.</param>
internal sealed class LayoutContext(IReadOnlyList<FontFamily> fallbacks, MissingCharacterPolicy policy, Action<Diagnostic> report)
{
    private const int MaxShapedTexts = 4096;

    /// <summary>About 150 pages of text. Longer documents are laid out again for drawing instead of being kept in memory.</summary>
    private const int MaxKeptCharacters = 500_000;

    private readonly record struct ShapingKey(string Text, FontFamily Font, bool Bold, bool Italic, string Language);

    private readonly OpenTypeShaper _shaper = new();
    private readonly Dictionary<ShapingKey, IReadOnlyList<ShapedRun>> _shaped = [];
    private readonly Dictionary<(FontFamily, bool, bool), TextPreparer> _preparers = [];
    private readonly HashSet<int> _reported = [];
    private int _keptCharacters;

    /// <summary>The page being laid out, from 1.</summary>
    public int PageNumber { get; set; } = 1;

    /// <summary>The number of pages of the document, as far as it is known.</summary>
    public int PageCount { get; set; } = 1;

    /// <summary>Turns text without line breaks into glyphs. The same text is only shaped once in a while.</summary>
    public IReadOnlyList<ShapedRun> Shape(string text, TextStyle style)
    {
        var key = new ShapingKey(text, style.Font, style.Bold, style.Italic, style.Language);
        if (_shaped.TryGetValue(key, out var known)) return known;
        if (_shaped.Count >= MaxShapedTexts) _shaped.Clear();
        return _shaped[key] = PreparerFor(style).Prepare(text, style.Language);
    }

    /// <summary>True if there is still room to keep a laid out text of this length for the next run.</summary>
    public bool MayKeep(int characters)
    {
        if (_keptCharacters + characters > MaxKeptCharacters) return false;
        _keptCharacters += characters;
        return true;
    }

    private TextPreparer PreparerFor(TextStyle style)
    {
        var key = (style.Font, style.Bold, style.Italic);
        if (_preparers.TryGetValue(key, out var preparer)) return preparer;
        var fonts = new FontSet(style.Font.Get(style.Bold, style.Italic),
            [.. fallbacks.Append(FontFamily.BuiltIn).Where(f => f != style.Font).Select(f => f.GetClosest(style.Bold, style.Italic))]);
        return _preparers[key] = new TextPreparer(_shaper, fonts, policy, report, _reported);
    }
}
