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
