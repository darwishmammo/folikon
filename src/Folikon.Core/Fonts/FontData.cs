using System.Buffers.Binary;
using System.Text;

namespace Folikon.Core.Fonts;

/// <summary>
/// Reads big-endian font data. Every access is checked, so damaged files give a
/// <see cref="FontException"/> instead of a crash, however late the damage is found.
/// </summary>
internal readonly struct FontData(ReadOnlyMemory<byte> data)
{
    public int Length => data.Length;

    public ReadOnlyMemory<byte> Memory => data;

    public ReadOnlySpan<byte> Span => data.Span;

    public byte U8(int offset) => Bytes(offset, 1)[0];

    public ushort U16(int offset) => BinaryPrimitives.ReadUInt16BigEndian(Bytes(offset, 2));

    public short I16(int offset) => BinaryPrimitives.ReadInt16BigEndian(Bytes(offset, 2));

    public uint U32(int offset) => BinaryPrimitives.ReadUInt32BigEndian(Bytes(offset, 4));

    /// <summary>A 32-bit offset or count, which must fit in the data.</summary>
    public int Offset32(int offset)
    {
        var value = U32(offset);
        return value <= (uint)data.Length ? (int)value : throw Damaged();
    }

    public string Tag(int offset) => Encoding.Latin1.GetString(Bytes(offset, 4));

    public ReadOnlySpan<byte> Bytes(int offset, int length)
    {
        Check(offset, length);
        return data.Span.Slice(offset, length);
    }

    public FontData Slice(int offset)
    {
        Check(offset, 0);
        return new(data[offset..]);
    }

    public FontData Slice(int offset, int length)
    {
        Check(offset, length);
        return new(data.Slice(offset, length));
    }

    private void Check(int offset, int length)
    {
        if (offset < 0 || length < 0 || (long)offset + length > data.Length) throw Damaged();
    }

    public static FontException Damaged() =>
        new("The font file is damaged or incomplete. Use a complete .ttf, .otf or .ttc file.");
}
