using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Folikon.Core.Tests.Images;

/// <summary>Image files for tests, and small edits to them.</summary>
internal static class TestImages
{
    public static byte[] Png(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "images", name + ".png"));

    /// <summary>A PNG with 8 bits per channel. Colour type 2 is RGB and 6 is RGB with transparency.</summary>
    public static byte[] BuildPng(int width, int height, byte colorType, byte[] rows, params (string Tag, byte[] Content)[] extra)
    {
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        (header[8], header[9]) = (8, colorType);
        return [0x89, .. "PNG\r\n\u001A\n"u8, .. Chunk("IHDR", header), .. extra.SelectMany(e => Chunk(e.Tag, e.Content)), .. Chunk("IDAT", Compress(rows)), .. Chunk("IEND", [])];
    }

    public static byte[] Chunk(string tag, byte[] content)
    {
        byte[] chunk = [0, 0, 0, 0, .. Encoding.ASCII.GetBytes(tag), .. content, 0, 0, 0, 0];
        BinaryPrimitives.WriteInt32BigEndian(chunk, content.Length);
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(8 + content.Length), Checksum(chunk.AsSpan(4, 4 + content.Length)));
        return chunk;
    }

    /// <summary>The parts of a JPEG file that say what it is, with picture data that means nothing.</summary>
    public static byte[] BuildJpeg(int width = 40, int height = 20, int channels = 3, byte bits = 8, byte frame = 0xC0, params byte[][] segments)
    {
        byte[] size = [bits, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, (byte)channels,
            .. Enumerable.Range(1, channels).SelectMany(c => new byte[] { (byte)c, 0x11, 0 })];
        byte[] scan = [(byte)channels, .. Enumerable.Range(1, channels).SelectMany(c => new byte[] { (byte)c, 0 }), 0, 63, 0];
        return [0xFF, 0xD8, .. segments.SelectMany(s => s), .. Segment(frame, size), .. Segment(0xDA, scan), .. PictureData, 0xFF, 0xD9];
    }

    /// <summary>With an escaped FF, a restart marker, and a second scan as in progressive files.</summary>
    public static byte[] PictureData => [0x12, 0xFF, 0x00, 0x34, 0xFF, 0xD0, 0x56, 0xFF, 0xDA, 0x00, 0x08, 1, 1, 0, 0, 63, 0, 0x78];

    public static byte[] Segment(byte marker, byte[] content) => [0xFF, marker, (byte)(content.Length + 2 >> 8), (byte)(content.Length + 2), .. content];

    /// <summary>The note in which cameras store how they were held.</summary>
    public static byte[] Orientation(int orientation, bool isLittleEndian)
    {
        byte[] Number(int value, int size) => [.. Enumerable.Range(0, size).Select(i => (byte)(value >> 8 * (isLittleEndian ? i : size - 1 - i)))];
        byte[] tiff = [.. isLittleEndian ? "II"u8 : "MM"u8, .. Number(42, 2), .. Number(8, 4), .. Number(2, 2),
            .. Number(0x010F, 2), .. Number(2, 2), .. Number(4, 4), .. "Cam\0"u8,
            .. Number(0x0112, 2), .. Number(3, 2), .. Number(1, 4), .. Number(orientation, 2), 0, 0, .. Number(0, 4)];
        return Segment(0xE1, [.. "Exif\0\0"u8, .. tiff]);
    }

    /// <summary>Makes all checksums right again, so that damage is not found by them alone.</summary>
    public static byte[] RepairChecksums(byte[] png)
    {
        for (var at = 8L; at + 12 <= png.Length;)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan((int)at));
            if (at + 12 + length > png.Length) break;
            var end = (int)(at + 8 + length);
            BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(end), Checksum(png.AsSpan((int)at + 4, end - (int)at - 4)));
            at = end + 4;
        }
        return png;
    }

    public static byte[] Compress(byte[] data)
    {
        var result = new MemoryStream();
        using (var zlib = new ZLibStream(result, CompressionLevel.Fastest)) zlib.Write(data);
        return result.ToArray();
    }

    /// <summary>The start of an ICC profile, which is all that programs look at before they trust one.</summary>
    public static byte[] ColorProfile(string colors = "RGB ", string kind = "mntr", byte version = 2)
    {
        var profile = new byte[200];
        BinaryPrimitives.WriteInt32BigEndian(profile, profile.Length);
        profile[8] = version;
        Encoding.ASCII.GetBytes(kind).CopyTo(profile, 12);
        Encoding.ASCII.GetBytes(colors).CopyTo(profile, 16);
        Encoding.ASCII.GetBytes("acsp").CopyTo(profile, 36);
        return profile;
    }

    private static uint Checksum(ReadOnlySpan<byte> data)
    {
        var sum = 0xFFFFFFFF;
        foreach (var b in data)
        {
            sum ^= b;
            for (var i = 0; i < 8; i++) sum = (sum & 1) != 0 ? 0xEDB88320 ^ sum >> 1 : sum >> 1;
        }
        return ~sum;
    }
}
