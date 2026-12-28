using System.Globalization;
using System.Text.RegularExpressions;
using Folikon.Core.Text;

namespace Folikon.Layout.Text;

/// <summary>Neighbouring glyphs in one font and style.</summary>
/// <param name="Run">The glyphs and the text they stand for.</param>
/// <param name="Style">How they look.</param>
/// <param name="Piece">Which part of the paragraph they come from.</param>
/// <param name="X">The distance from the start of the line, in points.</param>
internal readonly record struct TextSegment(ShapedRun Run, TextStyle Style, int Piece, double X)
{
    public double Width => Run.Advance * Style.Size / Run.Font.UnitsPerEm;
}

/// <summary>One line of a paragraph.</summary>
/// <param name="Start">Where its text starts in the paragraph.</param>
/// <param name="Text">Its text, including a space or line break at the end.</param>
/// <param name="Segments">What to draw.</param>
/// <param name="VisibleWidth">The width without spaces at the end.</param>
/// <param name="Height">The distance to the next line.</param>
/// <param name="Baseline">The distance from the top of the line to its baseline.</param>
internal sealed record TextLine(int Start, string Text, IReadOnlyList<TextSegment> Segments, double VisibleWidth, double Height, double Baseline);

/// <summary>Where the lines of a paragraph may end.</summary>
internal enum Wrapping
{
    /// <summary>Between words, and inside a word that is wider than a whole line. Never inside a number, an amount or a date.</summary>
    Anywhere,

    /// <summary>Only between words.</summary>
    BetweenWords,

    /// <summary>Only at the line breaks in the text.</summary>
    None,
}

/// <summary>
/// Divides the text of a paragraph into lines. The text is shaped once as a whole, so that kerning
/// and ligatures are right, and lines are then cut out of the result.
/// </summary>
internal sealed partial class LineBuilder
{
    private const char SoftHyphen = '\u00AD';

    /// <summary>What <see cref="Normalize"/> replaces.</summary>
    private static readonly System.Buffers.SearchValues<char> s_unusual = System.Buffers.SearchValues.Create("\r\v\f\u0085\u2028\u2029\t");

    /// <summary>No amount or date is longer. Longer rows of digits are references, which may be divided.</summary>
    private const int MaxNumberLength = 24;

    /// <summary>The smallest unit that a line can be cut between: a letter with its accents, or a ligature.</summary>
    /// <param name="Start">Where its text starts in the paragraph.</param>
    /// <param name="End">Where its text ends, including invisible characters after it.</param>
    /// <param name="Width">Its width in points.</param>
    /// <param name="Piece">Which part of the paragraph it comes from.</param>
    /// <param name="Run">The glyphs it is part of, or null if there is nothing to draw.</param>
    /// <param name="RunStart">Where the text of the run starts in the paragraph.</param>
    /// <param name="FirstGlyph">Its first glyph in the run.</param>
    /// <param name="EndGlyph">The glyph after its last one.</param>
    private readonly record struct Cluster(int Start, int End, double Width, int Piece, ShapedRun? Run, int RunStart, int FirstGlyph, int EndGlyph, bool IsSpace);

    private readonly LayoutContext _context;
    private readonly bool _breaksWords;
    private readonly TextStyle[] _styles;
    private readonly string _text;
    private readonly LineBreak[] _breaks;
    private readonly List<Cluster> _clusters;
    private bool[]? _characterStarts;

    public LineBuilder(IReadOnlyList<Inline> content, Wrapping wrapping, LayoutContext context)
    {
        _context = context;
        _breaksWords = wrapping == Wrapping.Anywhere;
        _styles = new TextStyle[content.Count];
        var pieces = new string[content.Count];
        for (var i = 0; i < pieces.Length; i++) (_styles[i], pieces[i]) = (content[i].Style, Normalize(content[i].TextFor(context)));
        _text = pieces.Length == 1 ? pieces[0] : string.Concat(pieces);
        _breaks = LineBreaker.Find(_text);
        if (wrapping == Wrapping.None) _breaks.AsSpan().Replace(LineBreak.Allowed, LineBreak.No);
        _clusters = new(_text.Length);
        var start = 0;
        for (var piece = 0; piece < pieces.Length; piece++)
        {
            var end = start + pieces[piece].Length;
            for (var lineStart = start; lineStart < end;)
            {
                var newline = _text.IndexOf('\n', lineStart, end - lineStart);
                var lineEnd = newline < 0 ? end : newline;
                if (lineEnd > lineStart) Shape(lineStart, lineEnd, piece, _clusters);
                if (newline >= 0) _clusters.Add(new(newline, newline + 1, 0, piece, null, newline, 0, 0, IsSpace: true));
                lineStart = lineEnd + (newline < 0 ? 0 : 1);
            }
            start = end;
        }
    }

    public int Length => _text.Length;

    /// <summary>All kinds of line breaks become \n, also those that Word uses. Tabs have no meaning in a paragraph and count as a space.</summary>
    private static string Normalize(string text) => !text.AsSpan().ContainsAny(s_unusual) ? text : text.Replace("\r\n", "\n", StringComparison.Ordinal)
        .Replace('\r', '\n').Replace('\v', '\n').Replace('\f', '\n').Replace('\u0085', '\n').Replace('\u2028', '\n').Replace('\u2029', '\n').Replace('\t', ' ');

    /// <summary>The lines from a place in the text up to its end.</summary>
    /// <param name="width">The width no line may exceed.</param>
    /// <param name="start">Where the first line starts.</param>
    public List<TextLine> Build(double width, int start)
    {
        var lines = new List<TextLine>();
        for (var first = FindCluster(start); first < _clusters.Count;)
        {
            var (end, hasHyphen) = FindEnd(first, width + Space.Tolerance);
            lines.Add(MakeLine(first, end, hasHyphen));
            first = end;
        }
        return lines;
    }

    public WidthNeeds MeasureWidth()
    {
        double least = 0, comfortable = 0, full = 0;
        double line = 0, word = 0, visibleWord = 0, character = 0;
        var wordStart = 0;
        for (var i = 0; i < _clusters.Count; i++)
        {
            var cluster = _clusters[i];
            if (!cluster.IsSpace)
            {
                full = Math.Max(full, line + cluster.Width);
                character = IsCharacterStart(cluster.Start) ? cluster.Width : character + cluster.Width;
                least = Math.Max(least, Math.Max(character, WidthAlone(cluster)));
                visibleWord = word + (IsWordEnd(i) ? WidthAlone(cluster) + HyphenAfter(cluster) : cluster.Width);
                comfortable = Math.Max(comfortable, visibleWord);
            }
            (line, word) = (line + cluster.Width, word + cluster.Width);
            if (_breaks[cluster.End - 1] != LineBreak.No)
            {
                if (IsNumber(wordStart, cluster.End)) least = Math.Max(least, visibleWord);
                (word, visibleWord, wordStart) = (0, 0, cluster.End);
            }
            if (IsNewline(cluster)) line = 0;
        }
        return new(_breaksWords ? least : comfortable, comfortable, Math.Max(full, comfortable));
    }

    /// <summary>A place where the line could end. SplitAt is a place inside the cluster, or -1 for its end.</summary>
    private readonly record struct Candidate(int Cluster, int SplitAt, bool HasHyphen);

    /// <summary>Finds the cluster after the last one of a line.</summary>
    private (int End, bool HasHyphen) FindEnd(int first, double width)
    {
        var total = 0.0;
        Candidate? best = null;
        for (var i = first; i < _clusters.Count; i++)
        {
            var cluster = _clusters[i];
            if (IsNewline(cluster)) return (i + 1, false);

            // A line can end inside a ligature, whose letters are then drawn one by one.
            for (var place = cluster.Start + 1; place < cluster.End; place++)
            {
                if (_breaks[place - 1] != LineBreak.Allowed) continue;
                var hyphen = _text[place - 1] == SoftHyphen;
                if (total + WidthOf(cluster.Start, place, cluster.Piece) + (hyphen ? HyphenWidth(cluster.Piece) : 0) <= width) best = new(i, place, hyphen);
            }

            if (!cluster.IsSpace && total + cluster.Width > width)
            {
                if (best is { } found) return Use(found);
                if (!_breaksWords || IsInNumber(i)) throw TooNarrow(first, width);
                // The word alone is wider than a line. Letters are not separated from their accents.
                var end = i;
                while (end > first && (!IsCharacterStart(_clusters[end].Start) || total - _clusters[end - 1].Width + WidthAlone(_clusters[end - 1]) > width))
                    total -= _clusters[--end].Width;
                return end > first ? (end, false) : throw TooNarrow(first, width);
            }

            if (_breaks[cluster.End - 1] == LineBreak.Allowed)
            {
                var hyphen = HyphenAfter(cluster);
                if (cluster.IsSpace || total + WidthAlone(cluster) + hyphen <= width) best = new(i, -1, hyphen > 0);
            }
            total += cluster.Width;
        }
        return (_clusters.Count, false);

        (int, bool) Use(Candidate candidate)
        {
            if (candidate.SplitAt < 0) return (candidate.Cluster + 1, candidate.HasHyphen);
            Split(candidate.Cluster, candidate.SplitAt);
            return (FindCluster(candidate.SplitAt), candidate.HasHyphen);
        }
    }

    private TextLine MakeLine(int first, int end, bool hasHyphen)
    {
        var segments = new List<TextSegment>();
        double x = 0, visible = 0, above = 0, below = 0;
        for (var i = first; i < end;)
        {
            var cluster = _clusters[i];
            var (styleAbove, styleBelow) = _styles[cluster.Piece].Extent();
            (above, below) = (Math.Max(above, styleAbove), Math.Max(below, styleBelow));

            // Glyphs that follow each other in the same run are drawn together.
            var next = i + 1;
            while (next < end && cluster.Run is not null && ReferenceEquals(_clusters[next].Run, cluster.Run) && _clusters[next].FirstGlyph == _clusters[next - 1].EndGlyph) next++;
            if (cluster.Run is not null) segments.Add(new(Slice(cluster, _clusters[next - 1]), _styles[cluster.Piece], cluster.Piece, x));
            for (; i < next; i++)
            {
                if (!_clusters[i].IsSpace) visible = x + (i == end - 1 && i + 1 < _clusters.Count ? WidthAlone(_clusters[i]) : _clusters[i].Width);
                x += _clusters[i].Width;
            }
        }

        var last = _clusters[end - 1];
        if (hasHyphen)
        {
            foreach (var run in _context.Shape("-", _styles[last.Piece])) segments.Add(new(run with { Text = SoftHyphen.ToString() }, _styles[last.Piece], last.Piece, visible));
            visible += HyphenWidth(last.Piece);
        }
        // Without a space, screen readers would join the last word with the first one of the next line.
        else if (IsNewline(last) && end < _clusters.Count && (end - 2 < first || !_clusters[end - 2].IsSpace))
        {
            foreach (var run in _context.Shape(" ", _styles[last.Piece])) segments.Add(new(run, _styles[last.Piece], last.Piece, x));
        }
        var start = _clusters[first].Start;
        return new(start, _text[start..last.End], segments, visible, above + below, above);
    }

    private static ShapedRun Slice(Cluster first, Cluster last)
    {
        var run = first.Run!;
        if (first.FirstGlyph == 0 && last.EndGlyph == run.Glyphs.Length && first.Start == first.RunStart) return run;
        var offset = first.Start - first.RunStart;
        var glyphs = new ShapedGlyph[last.EndGlyph - first.FirstGlyph];
        for (var i = 0; i < glyphs.Length; i++)
        {
            var glyph = run.Glyphs[first.FirstGlyph + i];
            glyphs[i] = glyph with { Cluster = glyph.Cluster - offset };
        }
        return new(run.Font, run.Text[offset..(last.End - first.RunStart)], glyphs);
    }

    /// <summary>Finds the clusters of a part of the text.</summary>
    private void Shape(int start, int end, int piece, List<Cluster> clusters)
    {
        var style = _styles[piece];
        var runStart = start;
        foreach (var run in _context.Shape(start == 0 && end == _text.Length ? _text : _text[start..end], style))
        {
            var glyphs = run.Glyphs;
            // Invisible characters have no glyph. Those at the start belong to no other cluster.
            var covered = glyphs.Length == 0 ? run.Text.Length : glyphs[0].Cluster;
            if (covered > 0) clusters.Add(new(runStart, runStart + covered, 0, piece, null, runStart, 0, 0, IsSpace: false));
            for (var first = 0; first < glyphs.Length;)
            {
                var next = first;
                var advance = 0;
                for (; next < glyphs.Length && glyphs[next].Cluster == glyphs[first].Cluster; next++) advance += glyphs[next].AdvanceX;
                int textStart = glyphs[first].Cluster, textEnd = next < glyphs.Length ? glyphs[next].Cluster : run.Text.Length;
                clusters.Add(new(runStart + textStart, runStart + textEnd, advance * style.Size / run.Font.UnitsPerEm, piece, run, runStart, first, next, IsSpace(run.Text.AsSpan(textStart..textEnd))));
                first = next;
            }
            runStart += run.Text.Length;
        }
    }

    /// <summary>True for spaces that may hang over the end of a line. Those that forbid a break do not.</summary>
    private static bool IsSpace(ReadOnlySpan<char> text)
    {
        foreach (var c in text)
            if (!char.IsWhiteSpace(c) || c is '\u00A0' or '\u2007' or '\u202F') return false;
        return true;
    }

    private bool IsNewline(Cluster cluster) => _text[cluster.Start] == '\n';

    private bool IsWordEnd(int index) => _breaks[_clusters[index].End - 1] != LineBreak.No;

    /// <summary>True if the word that a cluster belongs to is a number, an amount or a date.</summary>
    private bool IsInNumber(int index)
    {
        int first = index, last = index;
        while (first > 0 && !IsWordEnd(first - 1) && _clusters[index].Start - _clusters[first - 1].Start <= MaxNumberLength) first--;
        while (last + 1 < _clusters.Count && !IsWordEnd(last) && _clusters[last].End - _clusters[first].Start <= MaxNumberLength + 1) last++;
        return IsNumber(_clusters[first].Start, _clusters[last].End);
    }

    private bool IsNumber(int start, int end)
    {
        while (end > start && _text[end - 1] is ' ' or '\n') end--;
        return end > start && end - start <= MaxNumberLength && Number().IsMatch(_text.AsSpan(start..end));
    }

    /// <summary>
    /// Digits with separators, and the signs and currencies around them as all supported countries write them: "-1.234,50 €",
    /// "€ -5", "SEK 1,234", "CHF-1'234.50", "31.12.2026", "(12 %)". Codes with letters, such as an IBAN, are something else.
    /// </summary>
    [GeneratedRegex(@"^[(+\-\u2212]*(?:(?:\p{Sc}|[\p{L}.]{1,5}[\u00A0\u202F]|\p{Lu}{3}(?=[+\-\u2212]\d[\d'\u2019,]*[.,]\d))[\u00A0\u202F]?[+\-\u2212]?)?\d[\d.,'\u2019:/\-\u00A0\u202F]*(?:%|\p{Sc}|[\u00A0\u202F](?:%|\p{Sc}|[\p{L}.]{1,5}))?[).,;:!?]*$", RegexOptions.CultureInvariant)]
    private static partial Regex Number();

    private double WidthOf(int start, int end, int piece) => LayoutContext.WidthOf(_context.Shape(_text[start..end], _styles[piece]), _styles[piece]);

    /// <summary>The width at the end of a line. Inside the text, kerning with the next letter may have changed it.</summary>
    private double WidthAlone(Cluster cluster) => cluster.Run is null || cluster.IsSpace ? cluster.Width : _context.WidthAlone(_text.AsSpan(cluster.Start..cluster.End), _styles[cluster.Piece]);

    private double HyphenWidth(int piece) => _context.WidthAlone("-", _styles[piece]);

    private double HyphenAfter(Cluster cluster) => _text[cluster.End - 1] == SoftHyphen && cluster.End < _text.Length ? HyphenWidth(cluster.Piece) : 0;

    /// <summary>False inside a character that consists of several, such as a flag or a letter with an accent.</summary>
    private bool IsCharacterStart(int position)
    {
        if (_characterStarts is null)
        {
            _characterStarts = new bool[_text.Length];
            for (var i = 0; i < _text.Length; i += StringInfo.GetNextTextElementLength(_text, i)) _characterStarts[i] = true;
        }
        return _characterStarts[position];
    }

    /// <summary>The cluster that starts at a place, dividing one if the place is inside it.</summary>
    private int FindCluster(int position)
    {
        int low = 0, high = _clusters.Count;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (_clusters[middle].End <= position) low = middle + 1;
            else high = middle;
        }
        if (low == _clusters.Count || _clusters[low].Start == position) return low;
        Split(low, position);
        return FindCluster(position);
    }

    private void Split(int index, int position)
    {
        var cluster = _clusters[index];
        var parts = new List<Cluster>();
        Shape(cluster.Start, position, cluster.Piece, parts);
        Shape(position, cluster.End, cluster.Piece, parts);
        _clusters.RemoveAt(index);
        _clusters.InsertRange(index, parts);
    }

    private DocumentException TooNarrow(int first, double width)
    {
        var end = first;
        var needed = 0.0;
        while (end < _clusters.Count && !IsNewline(_clusters[end]))
        {
            needed += _clusters[end].Width;
            if (IsWordEnd(end++)) break;
        }
        var text = _text[_clusters[first].Start.._clusters[Math.Max(first, end - 1)].End].Trim();
        return new(string.Create(CultureInfo.InvariantCulture,
            $"There is no room for \"{(text.Length > 40 ? text[..40] + "…" : text)}\". It is {needed:0.#} points wide, but its place is too narrow with {width - Space.Tolerance:0.#} points. Make the column wider, or the text smaller."));
    }
}
