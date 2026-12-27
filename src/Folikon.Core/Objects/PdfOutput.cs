using System.Buffers;
using System.Security.Cryptography;
using System.Text;

namespace Folikon.Core.Objects;

/// <summary>Collects PDF bytes, counting and hashing them, until they are flushed to a stream.</summary>
internal sealed class PdfOutput : IBufferWriter<byte>
{
    private readonly ArrayBufferWriter<byte> _buffer = new();
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private long _flushed;
    private int _hashed;
    private byte _last = (byte)'\n';

    /// <summary>Total number of bytes ever written. The target stream is never asked.</summary>
    public long Position => _flushed + _buffer.WrittenCount;

    public int BufferedBytes => _buffer.WrittenCount;

    public void Advance(int count)
    {
        _buffer.Advance(count);
        if (count > 0) _last = _buffer.WrittenSpan[^1];
    }

    public Memory<byte> GetMemory(int sizeHint = 0) => _buffer.GetMemory(sizeHint);

    public Span<byte> GetSpan(int sizeHint = 0) => _buffer.GetSpan(sizeHint);

    public void WriteBytes(ReadOnlySpan<byte> bytes) => this.Write(bytes);

    public void WriteAscii(string text) => Advance(Encoding.ASCII.GetBytes(text, GetSpan(text.Length)));

    /// <summary>Writes a token, preceded by a space only if it would otherwise run into the previous one.</summary>
    public void WriteToken(string token)
    {
        if (IsRegular(_last) && IsRegular((byte)token[0])) WriteAscii(" ");
        WriteAscii(token);
    }

    public void FlushTo(Stream stream)
    {
        stream.Write(_buffer.WrittenSpan);
        Flushed();
    }

    public async Task FlushToAsync(Stream stream, CancellationToken ct)
    {
        await stream.WriteAsync(_buffer.WrittenMemory, ct).ConfigureAwait(false);
        Flushed();
    }

    /// <summary>SHA-256 of every byte written so far. More can be written afterwards.</summary>
    public byte[] FinishHash()
    {
        HashNewBytes();
        return _hash.GetCurrentHash();
    }

    private void Flushed()
    {
        HashNewBytes();
        _flushed += _buffer.WrittenCount;
        _hashed = 0;
        _buffer.ResetWrittenCount();
    }

    private void HashNewBytes()
    {
        _hash.AppendData(_buffer.WrittenSpan[_hashed..]);
        _hashed = _buffer.WrittenCount;
    }

    internal static bool IsRegular(byte b) => b > ' ' && "()<>[]{}/%"u8.IndexOf(b) < 0;
}
