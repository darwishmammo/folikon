using System.Collections;
using System.Collections.Concurrent;

namespace Folikon.Core.Fonts.Layout;

/// <summary>One lookup: a list of rules of the same type, tried in order.</summary>
internal sealed class Lookup
{
    private const int IgnoreFlags = 0x000E, UseMarkSet = 0x0010, MarkAttachmentMask = 0xFF00;

    private readonly BitArray _firstGlyphs;
    private readonly int _flags, _markSet;

    /// <param name="spend">Counts the work of reading the lookup, and stops if it is too much.</param>
    public Lookup(FontData data, int extensionType, int contextType, int glyphCount, Action<long> spend)
    {
        Type = data.U16(0);
        _flags = data.U16(2);
        var count = data.U16(4);
        if ((_flags & UseMarkSet) != 0) _markSet = data.U16(6 + 2 * count);

        spend(32L * count + glyphCount / 8);
        Subtables = new FontData[count];
        var declaredType = Type;
        for (var i = 0; i < count; i++)
        {
            var subtable = data.Slice(data.U16(6 + 2 * i));
            if (declaredType == extensionType)
            {
                Type = subtable.U16(2);
                subtable = subtable.Slice(subtable.Offset32(4));
            }
            Subtables[i] = subtable;
        }
        IsContext = Type == contextType;
        IsChainedContext = Type == contextType + 1;

        _firstGlyphs = new BitArray(glyphCount);
        foreach (var subtable in Subtables) Coverage.AddTo(FirstCoverage(subtable), _firstGlyphs, spend);
    }

    public int Type { get; }
    public bool IsContext { get; }
    public bool IsChainedContext { get; }
    public FontData[] Subtables { get; }

    /// <summary>A quick check that skips most lookups for most glyphs.</summary>
    public bool CanStartWith(ushort glyph) => glyph < _firstGlyphs.Length && _firstGlyphs[glyph];

    /// <summary>False if the lookup's flags say to act as if this glyph were not there.</summary>
    public bool Sees(ShapingGlyph glyph, GlyphDefinitions definitions, bool marksOnlyFilter = false)
    {
        var classFlag = glyph.Class is GlyphClass.Base or GlyphClass.Ligature or GlyphClass.Mark ? 1 << (int)glyph.Class : 0;
        if (!marksOnlyFilter && (_flags & IgnoreFlags & classFlag) != 0) return false;
        if (glyph.Class != GlyphClass.Mark) return true;
        if ((_flags & UseMarkSet) != 0) return definitions.IsInMarkSet(_markSet, glyph.Glyph);
        return (_flags & MarkAttachmentMask) == 0 || _flags >> 8 == glyph.MarkAttachmentClass;
    }

    private FontData FirstCoverage(FontData subtable)
    {
        var offset = (IsContext, IsChainedContext, subtable.U16(0)) switch
        {
            (true, _, 3) => 6,
            (_, true, 3) => 6 + 2 * subtable.U16(2),
            _ => 2,
        };
        return subtable.Slice(subtable.U16(offset));
    }
}

/// <summary>A 'GSUB' or 'GPOS' table: finds the lookups for a script, language and set of features.</summary>
internal sealed class LayoutTable
{
    // Roughly the number of bytes and steps needed to read all lookups of a font. The most demanding of 434
    // real fonts needed 600,000. Rules can share data, so small files can ask for much more.
    private const long MaxWork = 32 * 1024 * 1024;

    private readonly FontData _table, _scripts, _features, _lookups;
    private readonly ConcurrentDictionary<int, Lookup> _loaded = new();
    private readonly int _extensionType, _contextType, _glyphCount;
    private long _work;

    private LayoutTable(FontData table, int extensionType, int contextType, int glyphCount)
    {
        _table = table;
        (_extensionType, _contextType, _glyphCount) = (extensionType, contextType, glyphCount);
        (_scripts, _features, _lookups) = (Part(4), Part(6), Part(8));
    }

    public static LayoutTable? Substitutions(FontFace font) => font.File.TryGetData("GSUB", out var table) ? new(table, 7, 5, font.GlyphCount) : null;

    public static LayoutTable? Positions(FontFace font) => font.File.TryGetData("GPOS", out var table) ? new(table, 9, 7, font.GlyphCount) : null;

    /// <summary>Index numbers of all lookups for the features, in the order the font wants them applied.</summary>
    public int[] FindLookups(string scriptTag, string? languageTag, params ReadOnlySpan<string> features)
    {
        var result = new BitArray(ushort.MaxValue + 1);
        if (FindLanguage(scriptTag, languageTag) is { } language)
        {
            const int none = 0xFFFF;
            if (language.U16(2) != none) AddLookups(language.U16(2), result);
            var count = language.U16(4);
            for (var i = 0; i < count; i++)
            {
                var feature = language.U16(6 + 2 * i);
                if (features.Contains(_features.Tag(2 + 6 * feature))) AddLookups(feature, result);
            }
        }
        return [.. Enumerable.Range(0, result.Length).Where(i => result[i])];
    }

    /// <summary>True if the font offers the feature for this script and language.</summary>
    public bool HasFeature(string scriptTag, string? languageTag, string feature)
    {
        if (FindLanguage(scriptTag, languageTag) is not { } language) return false;
        var count = language.U16(4);
        for (var i = 0; i < count; i++)
            if (_features.Tag(2 + 6 * language.U16(6 + 2 * i)) == feature) return true;
        return false;
    }

    public Lookup? GetLookup(int index)
    {
        // This is the case for every glyph after the first few.
        if (_loaded.TryGetValue(index, out var known)) return known;
        if (index >= _lookups.U16(0)) return null;
        return _loaded.GetOrAdd(index, i => new Lookup(_lookups.Slice(_lookups.U16(2 + 2 * i)), _extensionType, _contextType, _glyphCount, Spend));
    }

    /// <summary>Threads share this count, which is why it is only used for work that happens once.</summary>
    private void Spend(long work)
    {
        if (Interlocked.Add(ref _work, work) > MaxWork) throw GlyphBuffer.TooMuchWork();
    }

    private FontData Part(int offset) => _table.Slice(_table.U16(offset));

    private void AddLookups(int featureIndex, BitArray result)
    {
        var feature = _features.Slice(_features.U16(2 + 6 * featureIndex + 4));
        var count = feature.U16(2);
        Spend(count);
        for (var i = 0; i < count; i++) result[feature.U16(4 + 2 * i)] = true;
    }

    private FontData? FindLanguage(string scriptTag, string? languageTag)
    {
        var script = FindRecord(_scripts, 0, scriptTag) ?? FindRecord(_scripts, 0, "DFLT") ?? FindRecord(_scripts, 0, "dflt") ?? FindRecord(_scripts, 0, "latn");
        if (script is not { } found) return null;
        if (languageTag is not null && FindRecord(found, 2, languageTag) is { } language) return language;
        return found.U16(0) is > 0 and var standard ? found.Slice(standard) : null;
    }

    private static FontData? FindRecord(FontData list, int countOffset, string tag)
    {
        var count = list.U16(countOffset);
        for (var i = 0; i < count; i++)
        {
            var record = countOffset + 2 + 6 * i;
            if (list.Tag(record) == tag) return list.Slice(list.U16(record + 4));
        }
        return null;
    }
}
