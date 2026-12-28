using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace Folikon.Core.Objects;

internal sealed class PdfArray(params IEnumerable<PdfObject> items) : PdfObject, IEnumerable<PdfObject>
{
    private readonly List<PdfObject> _items = [.. items];

    public int Count => _items.Count;

    public PdfObject this[int index] => _items[index];

    public void Add(PdfObject item) => _items.Add(item);

    public IEnumerator<PdfObject> GetEnumerator() => _items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    internal override void WriteTo(PdfOutput output)
    {
        output.WriteToken("["u8);
        foreach (var item in _items) item.WriteTo(output);
        output.WriteToken("]"u8);
    }
}

/// <summary>A dictionary that keeps its keys in the order they were added, so output is repeatable.</summary>
internal sealed class PdfDictionary : PdfObject
{
    private const int UsualSize = 8, MostWithoutIndex = 16;

    private readonly List<KeyValuePair<string, PdfObject>> _entries = new(UsualSize);

    /// <summary>Where each key is. Most dictionaries have so few that looking through them is faster.</summary>
    private Dictionary<string, int>? _index;

    public PdfObject this[string key]
    {
        get => TryGet(key, out var value) ? value : throw new KeyNotFoundException($"There is no '{key}'.");
        set
        {
            if (Find(key) is >= 0 and var place)
            {
                _entries[place] = new(key, value);
                return;
            }
            _entries.Add(new(key, value));
            if (_index is not null) _index[key] = _entries.Count - 1;
            else if (_entries.Count > MostWithoutIndex) _index = _entries.Index().ToDictionary(e => e.Item.Key, e => e.Index, StringComparer.Ordinal);
        }
    }

    public int Count => _entries.Count;

    public IEnumerable<string> Keys => _entries.Select(e => e.Key);

    public bool TryGet(string key, [MaybeNullWhen(false)] out PdfObject value)
    {
        var place = Find(key);
        value = place < 0 ? null : _entries[place].Value;
        return place >= 0;
    }

    internal override void WriteTo(PdfOutput output) => WriteTo(output, extraKey: null, extraValue: null);

    internal void WriteTo(PdfOutput output, string? extraKey, PdfObject? extraValue)
    {
        output.WriteToken("<<"u8);
        foreach (var (key, value) in _entries) WriteEntry(output, key, value);
        if (extraKey is not null) WriteEntry(output, extraKey, extraValue!);
        output.WriteToken(">>"u8);
    }

    private int Find(string key)
    {
        if (_index is not null) return _index.TryGetValue(key, out var place) ? place : -1;
        for (var i = 0; i < _entries.Count; i++)
            if (_entries[i].Key == key) return i;
        return -1;
    }

    private static void WriteEntry(PdfOutput output, string key, PdfObject value)
    {
        output.WriteName(key);
        value.WriteTo(output);
    }
}

/// <summary>Binary data with a dictionary. The length is added when it is written.</summary>
internal sealed class PdfStream(PdfDictionary dictionary, ReadOnlyMemory<byte> data) : PdfObject
{
    public PdfDictionary Dictionary => dictionary;

    public ReadOnlyMemory<byte> Data => data;

    internal override void WriteTo(PdfOutput output)
    {
        dictionary.WriteTo(output, "Length", new PdfInteger(data.Length));
        output.WriteBytes("\nstream\n"u8);
        output.WriteBytes(data.Span);
        output.WriteBytes("\nendstream"u8);
    }
}
