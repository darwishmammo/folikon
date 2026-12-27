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
        output.WriteToken("[");
        foreach (var item in _items) item.WriteTo(output);
        output.WriteToken("]");
    }
}

/// <summary>A dictionary that keeps its keys in the order they were added, so output is repeatable.</summary>
internal sealed class PdfDictionary : PdfObject
{
    private readonly OrderedDictionary<string, PdfObject> _entries = new(StringComparer.Ordinal);

    public PdfObject this[string key]
    {
        get => _entries[key];
        set => _entries[key] = value;
    }

    public IReadOnlyCollection<string> Keys => _entries.Keys;

    public bool TryGet(string key, [MaybeNullWhen(false)] out PdfObject value) => _entries.TryGetValue(key, out value);

    internal override void WriteTo(PdfOutput output) => WriteTo(output, extraKey: null, extraValue: null);

    internal void WriteTo(PdfOutput output, string? extraKey, PdfObject? extraValue)
    {
        output.WriteToken("<<");
        foreach (var (key, value) in _entries) WriteEntry(output, key, value);
        if (extraKey is not null) WriteEntry(output, extraKey, extraValue!);
        output.WriteToken(">>");
    }

    private static void WriteEntry(PdfOutput output, string key, PdfObject value)
    {
        output.WriteToken(PdfName.Escape(key));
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
        output.WriteAscii("\nstream\n");
        output.WriteBytes(data.Span);
        output.WriteAscii("\nendstream");
    }
}
