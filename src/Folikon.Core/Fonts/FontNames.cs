using System.Text;

namespace Folikon.Core.Fonts;

/// <summary>Reads the table with the names of a font.</summary>
internal static class FontNames
{
    public const int Family = 1, PostScript = 6, LargeFamily = 16;

    private const int MaxSize = 512; // bytes; real names are much shorter

    /// <summary>A name in English if possible, or null if the font does not have it.</summary>
    public static string? Find(FontData names, int id)
    {
        int found = 0, count = names.U16(2);
        for (var i = 0; i < count; i++)
        {
            var record = 6 + i * 12;
            if (names.U16(record + 6) != id) continue;
            // Prefer the US English Windows name; otherwise keep the first one found.
            var isPreferred = names.U16(record) == 3 && names.U16(record + 4) == 0x409;
            if (found == 0 || isPreferred) found = record;
        }
        if (found == 0) return null;
        var bytes = names.Bytes(names.U16(4) + names.U16(found + 10), Math.Min((int)names.U16(found + 8), MaxSize));
        return names.U16(found) == 1 ? Encoding.Latin1.GetString(bytes) : Encoding.BigEndianUnicode.GetString(bytes);
    }
}
