using System.Buffers.Binary;
using System.Text;
using Folikon.Core.Fonts;

namespace Folikon.Core.Tests.Fonts;

/// <summary>Font files for tests, and small edits to them.</summary>
internal static class TestFonts
{
    public static byte[] NotoRegular => Read("NotoSans-Regular.ttf");

    public static byte[] SourceSans => Read("SourceSans3-Regular.otf");

    public static byte[] Read(string file) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fonts", file));

    public static IEnumerable<(string Name, FontFace Face)> DefaultFaces =>
    [
        ("NotoSans-Regular.ttf", DefaultFonts.Regular), ("NotoSans-Bold.ttf", DefaultFonts.Bold),
        ("NotoSans-Italic.ttf", DefaultFonts.Italic), ("NotoSans-BoldItalic.ttf", DefaultFonts.BoldItalic),
    ];

    public static (int Offset, int Length) Table(byte[] font, string tag)
    {
        for (var i = 0; i < BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4)); i++)
        {
            var record = font.AsSpan(12 + i * 16);
            if (Encoding.ASCII.GetString(record[..4]) == tag)
                return (BinaryPrimitives.ReadInt32BigEndian(record[8..]), BinaryPrimitives.ReadInt32BigEndian(record[12..]));
        }
        throw new ArgumentException($"No table '{tag}'.");
    }

    public static byte[] WithEmbeddingRights(byte[] font, ushort fsType)
    {
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(Table(font, "OS/2").Offset + 8), fsType);
        return font;
    }

    /// <summary>Puts complete fonts into one .ttc file.</summary>
    public static byte[] Collection(params byte[][] fonts)
    {
        var headerSize = 12 + 4 * fonts.Length;
        var result = new byte[headerSize + fonts.Sum(f => f.Length)];
        "ttcf"u8.CopyTo(result);
        BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(4), 0x00010000);
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(8), fonts.Length);
        var position = headerSize;
        for (var f = 0; f < fonts.Length; f++)
        {
            BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(12 + 4 * f), position);
            fonts[f].CopyTo(result, position);
            for (var i = 0; i < BinaryPrimitives.ReadUInt16BigEndian(fonts[f].AsSpan(4)); i++)
            {
                var offset = result.AsSpan(position + 12 + i * 16 + 8);
                BinaryPrimitives.WriteInt32BigEndian(offset, BinaryPrimitives.ReadInt32BigEndian(offset) + position);
            }
            position += fonts[f].Length;
        }
        return result;
    }
}
