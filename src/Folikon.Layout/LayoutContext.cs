using Folikon.Core;
using Folikon.Core.Text;
using Folikon.Layout.Text;

namespace Folikon.Layout;

/// <summary>
/// Stops laying out a page because something on it shows the number of pages or the page of a heading, which are not known yet.
/// <see cref="Pages.DocumentLayout"/> then counts them and starts the page again.
/// </summary>
internal sealed class PageCountNeededException : Exception;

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

    /// <summary>The width of something in font units.</summary>
    /// <param name="UnitsPerEm">How many of them the font has for its size, or 0 if several fonts are needed.</param>
    private readonly record struct LetterWidth(int Units, int UnitsPerEm);

    private readonly record struct LetterStyle(FontFamily? Font, bool Bold, bool Italic, string Language);

    private readonly Dictionary<LetterStyle, Dictionary<string, LetterWidth>> _letters = [];
    private Dictionary<string, LetterWidth>.AlternateLookup<ReadOnlySpan<char>> _currentLetters;
    private LetterStyle _currentStyle;

    private readonly OpenTypeShaper _shaper = new();
    private readonly Dictionary<ShapingKey, IReadOnlyList<ShapedRun>> _shaped = [];
    private readonly Dictionary<(FontFamily, bool, bool), TextPreparer> _preparers = [];
    private readonly HashSet<int> _reported = [];
    private Dictionary<Anchor, int> _pageOf = [];
    private int _keptCharacters;

    /// <summary>All headings of the document that have a text, in the order in which they are read.</summary>
    public IReadOnlyList<Anchor> Headings { get; init; } = [];

    /// <summary>Says when nobody needs the document any more. Checked before each page and each row that is measured.</summary>
    public CancellationToken Cancellation { get; set; }

    /// <summary>The page being laid out, from 1.</summary>
    public int PageNumber { get; set; } = 1;

    /// <summary>The number of pages, or null while it is not known.</summary>
    public int? PageCount { get; set; } = 1;

    /// <summary>Set when something asks for the number of pages.</summary>
    public bool WasPageCountUsed { get; set; }

    /// <summary>
    /// How often something asked for the page number or the number of pages. If this grows while a block is
    /// measured, the result is only right for this page.
    /// </summary>
    public int PageUses { get; private set; }

    /// <summary>The number of the page for something that shows it.</summary>
    public int UsePageNumber()
    {
        PageUses++;
        return PageNumber;
    }

    /// <summary>True if developers want to see where blocks begin and end.</summary>
    public bool ShowsOutlines { get; set; }

    /// <summary>The number of pages for something that shows it. Stops the layout if it has to be found first.</summary>
    public int NeedPageCount()
    {
        WasPageCountUsed = true;
        PageUses++;
        return PageCount ?? throw new PageCountNeededException();
    }

    /// <summary>True while pages are only counted.</summary>
    public bool IsCounting { get; set; }

    /// <summary>For how many digits a table of contents leaves room.</summary>
    public int PageDigits { get; set; } = 2;

    /// <summary>Set when something asks for the number of digits.</summary>
    public bool WerePageDigitsUsed { get; set; }

    public int UsePageDigits()
    {
        WerePageDigitsUsed = true;
        PageUses++;
        return PageDigits;
    }

    /// <summary>The page on which a heading was when the pages were last counted, or null if that is not known.</summary>
    public int? PageOf(Anchor anchor) => _pageOf.TryGetValue(anchor, out var page) ? page : null;

    /// <summary>The page of a heading for something that shows it. Stops the layout if it has to be found first. While pages are counted, the result can be wrong.</summary>
    public int NeedPageOf(Anchor anchor) => PageOf(anchor) ?? (IsCounting ? 0 : throw new PageCountNeededException());

    /// <summary>Remembers where the headings are.</summary>
    public void SetPages(Dictionary<Anchor, int> pageOf) => _pageOf = pageOf;

    /// <summary>Adds an outline to the part of a block, if developers want to see it.</summary>
    public Placement Outline(Placement placement, double width) =>
        ShowsOutlines && placement.Part is { Height: > 0 } part ? placement with { Part = new OutlineFragment(part, width) } : placement;

    /// <summary>Turns text without line breaks into glyphs. The same text is only shaped once in a while.</summary>
    public IReadOnlyList<ShapedRun> Shape(string text, TextStyle style)
    {
        var key = new ShapingKey(text, style.Font, style.Bold, style.Italic, style.Language);
        if (_shaped.TryGetValue(key, out var known)) return known;
        if (_shaped.Count >= MaxShapedTexts) _shaped.Clear();
        return _shaped[key] = PreparerFor(style).Prepare(text, style.Language);
    }

    /// <summary>The width of a letter without any neighbours. Every letter could be the last one of a line, so this is asked very often.</summary>
    public double WidthAlone(ReadOnlySpan<char> letter, TextStyle style)
    {
        var letterStyle = new LetterStyle(style.Font, style.Bold, style.Italic, style.Language);
        if (_currentStyle != letterStyle)
        {
            if (!_letters.TryGetValue(letterStyle, out var letters)) _letters[letterStyle] = letters = new(StringComparer.Ordinal);
            (_currentStyle, _currentLetters) = (letterStyle, letters.GetAlternateLookup<ReadOnlySpan<char>>());
        }
        if (!_currentLetters.TryGetValue(letter, out var width))
        {
            if (_currentLetters.Dictionary.Count >= MaxShapedTexts) _currentLetters.Dictionary.Clear();
            _currentLetters[letter] = width = Shape(letter.ToString(), style) is [var run] ? new((int)run.Advance, run.Font.UnitsPerEm) : default;
        }
        // The same calculation as for whole texts, so that both are rounded in the same way.
        return width.UnitsPerEm > 0 ? width.Units * style.Size / width.UnitsPerEm : WidthOf(Shape(letter.ToString(), style), style);
    }

    public static double WidthOf(IReadOnlyList<ShapedRun> runs, TextStyle style)
    {
        var width = 0.0;
        for (var i = 0; i < runs.Count; i++) width += runs[i].Advance * style.Size / runs[i].Font.UnitsPerEm;
        return width;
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
