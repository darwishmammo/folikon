namespace Folikon.Core.Fonts.Layout;

internal enum GlyphClass { None = 0, Base = 1, Ligature = 2, Mark = 3, Component = 4 }

/// <summary>A glyph while it is being shaped.</summary>
internal sealed class ShapingGlyph
{
    public int CodePoint;
    public ushort Glyph;
    public int Cluster;
    public bool IsMarkCharacter;

    /// <summary>Invisible characters take part in matching and are removed at the end.</summary>
    public bool IsInvisible;

    /// <summary>A normal space standing in for a narrow one that the font lacks.</summary>
    public bool IsNarrowSpace;

    public GlyphClass Class;
    public int MarkAttachmentClass;

    // Which ligature this glyph is, or which part of a ligature an accent belongs to.
    public int LigatureId;
    public int LigatureComponent;
    public int LigatureSize;

    /// <summary>One of several glyphs that replaced a single one.</summary>
    public bool IsMultiplied;

    public int AdvanceX, OffsetX, OffsetY;

    /// <summary>For accents: how far back the glyph they sit on is. 0 means not attached.</summary>
    public int AttachedTo;

    public bool IsNonJoiner => CodePoint == 0x200C;

    /// <summary>How many characters this glyph joined.</summary>
    public int ComponentCount => Class == GlyphClass.Ligature && LigatureSize > 0 ? LigatureSize : 1;
}

/// <summary>The glyphs of one run, changed in place by the font's layout rules.</summary>
internal sealed class GlyphBuffer
{
    private readonly List<ShapingGlyph> _glyphs;
    private int _lastLigatureId;
    private long _work;

    public GlyphBuffer(List<ShapingGlyph> glyphs)
    {
        _glyphs = glyphs;
        // Real fonts stay far below these limits: the most demanding of 434 needed 206 units of work per glyph.
        MaxLength = Math.Max(1024, glyphs.Count * 64);
        MaxWork = Math.Max(1_000_000, glyphs.Count * 4096L);
    }

    public int MaxLength { get; }
    public long MaxWork { get; }
    public int Count => _glyphs.Count;
    public ShapingGlyph this[int index] => _glyphs[index];

    /// <summary>
    /// Counts work: one for each rule that is looked at and each glyph that is compared. Rules can share
    /// data and call each other, so a small font could otherwise ask for hours of work.
    /// </summary>
    public void Spend(long work = 1)
    {
        if ((_work += work) > MaxWork) throw TooMuchWork();
    }

    public int NewLigatureId() => ++_lastLigatureId;

    public void InsertAfter(int index, ShapingGlyph glyph)
    {
        if (_glyphs.Count >= MaxLength) throw TooMuchWork();
        SpendMove(index);
        _glyphs.Insert(index + 1, glyph);
    }

    /// <summary>Removes a glyph whose characters are already represented by another one.</summary>
    public void RemoveMerged(int index)
    {
        SpendMove(index);
        _glyphs.RemoveAt(index);
    }

    /// <summary>Removes a glyph and gives its characters to a neighbour.</summary>
    public void Remove(int index)
    {
        var cluster = _glyphs[index].Cluster;
        var survives = (index + 1 < Count && _glyphs[index + 1].Cluster == cluster) || (index > 0 && _glyphs[index - 1].Cluster == cluster);
        if (!survives && index == 0 && Count > 1) MergeClusters(0, 2);
        SpendMove(index);
        _glyphs.RemoveAt(index);
    }

    /// <summary>Makes the glyphs from start up to (not including) end one unit of text.</summary>
    public void MergeClusters(int start, int end)
    {
        if (end - start < 2) return;
        while (end < Count && _glyphs[end - 1].Cluster == _glyphs[end].Cluster) end++;
        while (start > 0 && _glyphs[start - 1].Cluster == _glyphs[start].Cluster) start--;
        Spend((end - start) / 8);
        var cluster = int.MaxValue;
        for (var i = start; i < end; i++) cluster = Math.Min(cluster, _glyphs[i].Cluster);
        for (var i = start; i < end; i++) _glyphs[i].Cluster = cluster;
    }

    /// <summary>Counts the glyphs that move up or down when one is added or removed. Moving them is fast, but not free.</summary>
    private void SpendMove(int index) => Spend((Count - index) / 32);

    public static FontException TooMuchWork() =>
        new("The font's layout rules need far more work than a real font does, so the font file is probably damaged. Use another copy of the font.");
}
