using System.Diagnostics.CodeAnalysis;

namespace Folikon.Core.Fonts;

/// <summary>The table directory of a .ttf or .otf file, or of one font in a .ttc collection.</summary>
internal sealed class SfntFile
{
    private readonly Dictionary<string, FontData> _tables = new(StringComparer.Ordinal);

    private SfntFile(ReadOnlyMemory<byte> data) => Data = data;

    /// <summary>The complete file, including other fonts of a collection.</summary>
    public ReadOnlyMemory<byte> Data { get; }

    public bool IsCollection => Data.Span.StartsWith("ttcf"u8);

    public IReadOnlyCollection<string> Tags => _tables.Keys;

    public static SfntFile Parse(ReadOnlyMemory<byte> data, int collectionIndex = 0)
    {
        var file = new FontData(data);
        var signature = file.Length >= 4 ? file.Tag(0) : "";
        if (signature is "wOFF" or "wOF2")
            throw new FontException("This is a web font (.woff or .woff2). Convert it to .ttf or .otf, or ask the font's supplier for that version.");

        var start = signature == "ttcf" ? FindInCollection(file, collectionIndex) : 0;
        if (signature != "ttcf" && collectionIndex != 0)
            throw new FontException($"Font number {collectionIndex} was requested, but this file holds a single font. Use index 0.");
        if (signature != "ttcf" && signature is not ("\0\u0001\0\0" or "OTTO" or "true"))
            throw new FontException("This is not a font file that Folikon can read. Use a .ttf, .otf or .ttc file.");

        var result = new SfntFile(data);
        var count = file.U16(start + 4);
        for (var i = 0; i < count; i++)
        {
            var record = start + 12 + i * 16;
            result._tables.TryAdd(file.Tag(record), file.Slice(file.Offset32(record + 8), file.Offset32(record + 12)));
        }
        return result;
    }

    public bool TryGetTable(string tag, out ReadOnlyMemory<byte> table)
    {
        var found = _tables.TryGetValue(tag, out var data);
        table = data.Memory;
        return found;
    }

    public bool TryGetData(string tag, [MaybeNullWhen(false)] out FontData table) => _tables.TryGetValue(tag, out table);

    public FontData Require(string tag) => _tables.TryGetValue(tag, out var table)
        ? table
        : throw new FontException($"The font file has no '{tag.TrimEnd()}' table, so it cannot be used in a PDF. Use a complete .ttf or .otf file.");

    private static int FindInCollection(FontData file, int index)
    {
        var count = file.Offset32(8);
        if (index < 0 || index >= count)
            throw new FontException($"Font number {index} was requested, but this collection holds {count} fonts, numbered from 0.");
        return file.Offset32(12 + 4 * index);
    }
}
