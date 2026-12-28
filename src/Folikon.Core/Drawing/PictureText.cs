using System.Globalization;
using System.Text;
using Folikon.Core.Fonts;
using Folikon.Core.Text;

namespace Folikon.Core.Drawing;

internal enum TextAnchor { Start, Middle, End }

/// <summary>Which height of the letters stands at the place of the text.</summary>
internal enum TextBaseline { Alphabetic, Middle, Central, Hanging, Mathematical, Top, Bottom }

/// <summary>Where a letter is, if the file says so. Distances are in the units of the text.</summary>
/// <param name="X">The place of the letter, or null if it follows the one before it.</param>
/// <param name="Dx">How much farther it is.</param>
/// <param name="Rotation">How far it is turned clockwise, in degrees.</param>
internal readonly record struct LetterPlace(double? X, double? Y, double Dx, double Dy, double Rotation);

/// <summary>Part of a text in one style.</summary>
internal sealed record TextSpan
{
    public required string Text { get; init; }
    public required double Size { get; init; }
    public bool IsBold { get; init; }
    public bool IsItalic { get; init; }

    /// <summary>The first font that the file asks for, or null.</summary>
    public string? FontName { get; init; }

    public double LetterSpacing { get; init; }
    public double WordSpacing { get; init; }
    public TextAnchor Anchor { get; init; }
    public TextBaseline Baseline { get; init; }

    /// <summary>How far the letters are moved up, for example for a square metre.</summary>
    public double Shift { get; init; }

    public Paint? Fill { get; init; }
    public Paint? Stroke { get; init; }
    public Pen? Pen { get; init; }
    public bool StrokesFirst { get; init; }

    /// <summary>One for each UTF-16 character, or null if the letters simply follow each other.</summary>
    public IReadOnlyList<LetterPlace>? Places { get; init; }
}

/// <summary>Says how long a part of the text has to be.</summary>
/// <param name="Start">Its first character, counted over all spans.</param>
/// <param name="End">The character after its last one.</param>
/// <param name="ChangesLetters">True if the letters become wider or narrower, and not the space between them.</param>
internal readonly record struct TextLength(int Start, int End, double Length, bool ChangesLetters);

/// <summary>Letters that are drawn together.</summary>
/// <param name="X">Where they begin, in the units of the text.</param>
/// <param name="Y">The height of their baseline, growing downwards.</param>
/// <param name="ScaleX">How much wider than usual they are.</param>
internal readonly record struct PlacedText(ShapedRun Run, TextSpan Span, double X, double Y, double Rotation, double ScaleX);

/// <summary>Places the letters of a text in a picture, as soon as its font is known.</summary>
internal static class PictureText
{
    /// <summary>Shapes letters one by one. The same ones come again and again, so it remembers them for one text.</summary>
    private sealed class LetterShaper(IPictureFonts fonts)
    {
        private readonly Dictionary<(string, bool, bool), IReadOnlyList<ShapedRun>> _letters = [];
        private readonly Dictionary<(string, string, bool, bool), int> _kerning = [];

        public IReadOnlyList<ShapedRun> Shape(string letter, TextSpan span)
        {
            var key = (letter, span.IsBold, span.IsItalic);
            return _letters.TryGetValue(key, out var known) ? known : _letters[key] = fonts.Shape(letter, span.IsBold, span.IsItalic);
        }

        /// <summary>How much closer or farther than usual the font wants two letters to be, in its own units.</summary>
        public int Kerning(string first, string second, TextSpan span)
        {
            var key = (first, second, span.IsBold, span.IsItalic);
            if (_kerning.TryGetValue(key, out var known)) return known;
            if (fonts.Shape(first + second, span.IsBold, span.IsItalic) is not [var both] || Shape(first, span) is not [var a] || Shape(second, span) is not [var b]) return _kerning[key] = 0;
            // Letters that are drawn as one have no distance.
            return _kerning[key] = both.Glyphs.Count == a.Glyphs.Count + b.Glyphs.Count ? Advance(both) - Advance(a) - Advance(b) : 0;

            static int Advance(ShapedRun run) => run.Glyphs.Sum(g => g.AdvanceX);
        }
    }

    /// <summary>Letters without any instructions between them.</summary>
    private sealed class Segment(TextSpan span, int start, LetterPlace place, IReadOnlyList<ShapedRun> runs, int letters)
    {
        public TextSpan Span => span;
        public int Start => start;
        public LetterPlace Place => place;
        public IReadOnlyList<ShapedRun> Runs { get; set; } = runs;
        public int Letters => letters;
        public double ScaleX { get; set; } = 1;
        public double Width => Runs.Sum(r => WidthOf(r, span.Size)) * ScaleX;

        /// <summary>The space after the last letter, which belongs to the text but not to its visible width.</summary>
        public double SpaceAtEnd { get; set; } = letters > 0 ? span.LetterSpacing : 0;
    }

    public static IReadOnlyList<PlacedText> LayOut(DrawingStep.Text text, IPictureFonts fonts)
    {
        var segments = Divide(text, fonts);
        foreach (var length in text.Lengths) Fit(segments, length);

        var result = new List<PlacedText>();
        double x = 0, y = 0;
        for (var first = 0; first < segments.Count;)
        {
            // A new place starts a new part, which is aligned for itself.
            var end = first + 1;
            while (end < segments.Count && segments[end].Place is { X: null, Y: null }) end++;
            var part = segments[first..end];
            (x, y) = (part[0].Place.X ?? x, part[0].Place.Y ?? y);
            x += Align(part);
            foreach (var segment in part)
            {
                (x, y) = (x + segment.Place.Dx, y + segment.Place.Dy);
                var place = x;
                foreach (var run in segment.Runs)
                {
                    result.Add(new(run, segment.Span, place, y + BaselineOf(segment.Span, fonts), segment.Place.Rotation, segment.ScaleX));
                    place += WidthOf(run, segment.Span.Size) * segment.ScaleX;
                }
                x += segment.Width;
            }
            first = end;
        }
        return result;
    }

    /// <summary>How far a part of the text has to move so that its beginning, middle or end is at its place.</summary>
    private static double Align(List<Segment> part)
    {
        // Letters can also be moved back, so the last one is not always at the end.
        double x = 0, left = double.MaxValue, right = double.MinValue;
        foreach (var segment in part)
        {
            x += segment.Place.Dx;
            var end = x + segment.Width - (segment == part[^1] ? segment.SpaceAtEnd * segment.ScaleX : 0);
            (left, right) = (Math.Min(left, Math.Min(x, end)), Math.Max(right, Math.Max(x, end)));
            x += segment.Width;
        }
        return part[0].Place.Dx - part[0].Span.Anchor switch { TextAnchor.Middle => (left + right) / 2, TextAnchor.End => right, _ => left };
    }

    /// <summary>The rectangle around all letters, from the highest to the lowest that their fonts have.</summary>
    public static Area? BoundsOf(IEnumerable<PlacedText> letters, Matrix matrix)
    {
        Area? area = null;
        foreach (var (run, span, x, y, rotation, scale) in letters)
        {
            double up = run.Font.Ascender * span.Size / run.Font.UnitsPerEm, down = -run.Font.Descender * span.Size / run.Font.UnitsPerEm;
            var box = VectorPath.Rectangle(0, -up, Math.Max(0, WidthOf(run, span.Size) * scale), up + down).Transform(PlaceOf(x, y, rotation).Then(matrix));
            if (box.Bounds() is { } own) area = area?.Union(own) ?? own;
        }
        return area;
    }

    public static Matrix PlaceOf(double x, double y, double rotation)
    {
        var (sin, cos) = Math.SinCos(rotation % 360 * Math.PI / 180);
        return new(cos, sin, -sin, cos, x, y);
    }

    private static List<Segment> Divide(DrawingStep.Text text, IPictureFonts fonts)
    {
        var segments = new List<Segment>();
        var offset = 0;
        var letterShaper = new LetterShaper(fonts);
        var (isEdge, hasLength) = PlacesOf(text.Lengths, text.Spans.Sum(s => s.Text.Length));
        foreach (var span in text.Spans)
        {
            if (EvenSpacing(span, fonts, letterShaper) is { } even)
            {
                segments.Add(new(span, offset, span.Places![0], Space(span, span.Text, even, letterShaper, out var count), count));
                offset += span.Text.Length;
                continue;
            }
            for (var start = 0; start < span.Text.Length;)
            {
                var end = EndOfLetter(span.Text, start);
                var place = span.Places?[start] ?? default;
                // Turned letters stand alone. Otherwise the text goes on up to the next instruction.
                while (end < span.Text.Length && place.Rotation == 0 && (span.Places?[end] ?? default) == default && isEdge?[offset + end] != true) end = EndOfLetter(span.Text, end);
                var content = span.Text[start..end];
                var isSpaced = span.LetterSpacing != 0 || span.WordSpacing != 0 || hasLength?[offset + start] == true;
                var letters = 0;
                var runs = isSpaced ? Space(span, content, span.LetterSpacing, letterShaper, out letters) : fonts.Shape(content, span.IsBold, span.IsItalic);
                segments.Add(new(span, offset + start, place, runs, letters));
                start = end;
            }
            offset += span.Text.Length;
        }
        // Some pairs of letters are closer than others, wherever the text is divided.
        for (var i = 0; i + 1 < segments.Count; i++)
        {
            var (segment, next) = (segments[i], segments[i + 1]);
            if (next.Place is not { X: null, Y: null } || (segment.Span.Size, segment.Span.IsBold, segment.Span.IsItalic) != (next.Span.Size, next.Span.IsBold, next.Span.IsItalic) || segment.Runs is not [.., var last] || next.Runs is not [var following, ..]) continue;
            var kerning = letterShaper.Kerning(LastLetter(last.Text), following.Text[..EndOfLetter(following.Text, 0)], segment.Span);
            if (kerning != 0) segment.Runs = [.. segment.Runs.SkipLast(1), last with { Glyphs = [.. last.Glyphs.SkipLast(1), last.Glyphs[^1] with { AdvanceX = last.Glyphs[^1].AdvanceX + kerning }] }];
        }
        return segments;

        static string LastLetter(string text)
        {
            var start = 0;
            for (var end = EndOfLetter(text, 0); end < text.Length; end = EndOfLetter(text, end)) start = end;
            return text[start..];
        }
    }

    /// <summary>For each letter, whether a part with a fixed length begins or ends before it, and whether it is in such a part. Null if there are none.</summary>
    private static (bool[]? IsEdge, bool[]? HasLength) PlacesOf(IReadOnlyList<TextLength> lengths, int letters)
    {
        if (lengths.Count == 0) return default;
        var (isEdge, hasLength, changes) = (new bool[letters + 1], new bool[letters + 1], new int[letters + 1]);
        foreach (var length in lengths)
        {
            isEdge[length.Start] = isEdge[length.End] = true;
            changes[length.Start]++;
            changes[length.End]--;
        }
        var open = 0;
        for (var i = 0; i <= letters; i++) hasLength[i] = (open += changes[i]) > 0;
        return (isEdge, hasLength);
    }

    /// <summary>
    /// The extra space for a text whose letters were placed one by one for another font. In the font of the document, their
    /// distances would look random, so only the first and the last place count. Null if the letters can stay where they are.
    /// </summary>
    private static double? EvenSpacing(TextSpan span, IPictureFonts fonts, LetterShaper letterShaper)
    {
        if (span.Places is not { Count: > 1 } places || span.FontName is null) return null;
        var font = fonts.Get(span.IsBold, span.IsItalic);
        if (span.FontName.Equals(font.FamilyName, StringComparison.OrdinalIgnoreCase)) return null;
        var (last, letters) = (0, 0);
        for (var i = 0; i < span.Text.Length; i = EndOfLetter(span.Text, i))
        {
            if (places[i].X is null || places[i].Rotation != 0 || places[i].Dx != 0 || places[i].Dy != 0 || i > 0 && places[i].Y is { } y && y != places[0].Y) return null;
            (last, letters) = (i, letters + 1);
        }
        if (letters < 2) return null;
        var usual = Space(span, span.Text[..last], 0, letterShaper, out _).Sum(r => WidthOf(r, span.Size));
        return (places[last].X!.Value - places[0].X!.Value - usual) / (letters - 1);
    }

    /// <summary>Makes a part of the text as long as the file wants it.</summary>
    private static void Fit(List<Segment> segments, TextLength wanted)
    {
        // They are in the order of the text.
        var first = FirstFrom(segments, wanted.Start);
        var inside = segments[first..FirstFrom(segments, wanted.End)];
        var letters = inside.Sum(s => s.Letters);
        if (letters == 0) return;
        var width = inside.Sum(s => s.Width + s.Place.Dx) - inside[^1].SpaceAtEnd * inside[^1].ScaleX;
        if (wanted.ChangesLetters && width > 0)
        {
            foreach (var segment in inside) segment.ScaleX *= wanted.Length / width;
        }
        else if (!wanted.ChangesLetters && letters > 1)
        {
            var extra = (wanted.Length - width) / (letters - 1);
            foreach (var segment in inside) (segment.Runs, segment.SpaceAtEnd) = ([.. segment.Runs.Select(r => Widen(r, segment.Span.Size, extra))], segment.SpaceAtEnd + extra);
        }
    }

    /// <summary>The number of segments that begin before a letter.</summary>
    private static int FirstFrom(List<Segment> segments, int letter)
    {
        var (low, high) = (0, segments.Count);
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (segments[middle].Start < letter) low = middle + 1;
            else high = middle;
        }
        return low;
    }

    /// <summary>Shapes each letter for itself, without ligatures, and adds space after it.</summary>
    private static List<ShapedRun> Space(TextSpan span, string text, double spacing, LetterShaper letterShaper, out int letters)
    {
        var runs = new List<ShapedRun>();
        // One run for neighbours in the same font keeps the text together for people who copy it.
        var (font, runText, glyphs) = ((FontFace?)null, new StringBuilder(), new List<ShapedGlyph>());
        letters = 0;
        for (var start = 0; start < text.Length;)
        {
            var end = EndOfLetter(text, start);
            var letter = text[start..end];
            var kerning = end < text.Length ? letterShaper.Kerning(letter, text[end..EndOfLetter(text, end)], span) : 0;
            foreach (var run in letterShaper.Shape(letter, span))
            {
                if (!ReferenceEquals(font, run.Font)) FinishRun();
                font = run.Font;
                var spaced = Widen(run, span.Size, spacing + (text[start] == ' ' ? span.WordSpacing : 0)).Glyphs;
                for (var i = 0; i < spaced.Count; i++) glyphs.Add(spaced[i] with { Cluster = spaced[i].Cluster + runText.Length, AdvanceX = spaced[i].AdvanceX + (i == spaced.Count - 1 ? kerning : 0) });
                runText.Append(run.Text);
            }
            letters++;
            start = end;
        }
        FinishRun();
        return runs;

        void FinishRun()
        {
            if (font is not null) runs.Add(new(font, runText.ToString(), [.. glyphs]));
            runText.Clear();
            glyphs.Clear();
        }
    }

    /// <summary>Adds space after the last glyph of each letter.</summary>
    private static ShapedRun Widen(ShapedRun run, double size, double spacing)
    {
        if (spacing == 0) return run;
        var units = (int)Math.Clamp(Math.Round(spacing * run.Font.UnitsPerEm / size), -1e6, 1e6);
        var glyphs = run.Glyphs.ToArray();
        for (var i = 0; i < glyphs.Length; i++)
            if (i == glyphs.Length - 1 || glyphs[i + 1].Cluster != glyphs[i].Cluster) glyphs[i] = glyphs[i] with { AdvanceX = glyphs[i].AdvanceX + units };
        return run with { Glyphs = glyphs };
    }

    /// <summary>How far the letters are below the place of the text.</summary>
    private static double BaselineOf(TextSpan span, IPictureFonts fonts)
    {
        var font = fonts.Get(span.IsBold, span.IsItalic);
        var height = span.Baseline switch
        {
            TextBaseline.Middle => font.XHeight / 2.0,
            TextBaseline.Central => (font.Ascender + font.Descender) / 2.0,
            TextBaseline.Hanging => font.Ascender * 0.8,
            TextBaseline.Mathematical => font.Ascender / 2.0,
            TextBaseline.Top => font.Ascender,
            TextBaseline.Bottom => font.Descender,
            _ => 0,
        };
        return height * span.Size / font.UnitsPerEm - span.Shift;
    }

    private static int EndOfLetter(string text, int start) => start + StringInfo.GetNextTextElementLength(text, start);

    private static double WidthOf(ShapedRun run, double size) => run.Glyphs.Sum(g => (double)g.AdvanceX) * size / run.Font.UnitsPerEm;
}
