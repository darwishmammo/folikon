using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Folikon.Core.Objects;

/// <summary>
/// Collects PDF bytes until they are flushed to a stream. A long document has millions of names and numbers, so they are
/// written directly, without a string for each of them.
/// </summary>
internal sealed class PdfOutput : IBufferWriter<byte>
{
    private const int SmallestBuffer = 1024, LongestNumber = 32;

    /// <summary>Characters that names can have as they are.</summary>
    private static readonly SearchValues<char> Plain = SearchValues.Create([.. Enumerable.Range('!', '~' - '!' + 1).Select(i => (char)i).Where(c => c != '#' && IsRegular((byte)c))]);

    private byte[] _buffer = [];
    private int _count, _hashed;
    private IncrementalHash? _hash;
    private long _flushed;
    private byte _last = (byte)'\n';

    /// <summary>Total number of bytes ever written. The target stream is never asked.</summary>
    public long Position => _flushed + _count;

    public int BufferedBytes => _count;

    /// <summary>What was not flushed yet. Only valid until something else is written.</summary>
    public ReadOnlyMemory<byte> Written => _buffer.AsMemory(0, _count);

    public void Advance(int count)
    {
        if (count <= 0) return;
        _count += count;
        _last = _buffer[_count - 1];
    }

    public Memory<byte> GetMemory(int sizeHint = 0)
    {
        MakeRoom(sizeHint);
        return _buffer.AsMemory(_count);
    }

    public Span<byte> GetSpan(int sizeHint = 0)
    {
        MakeRoom(sizeHint);
        return _buffer.AsSpan(_count);
    }

    public void WriteBytes(ReadOnlySpan<byte> bytes)
    {
        bytes.CopyTo(GetSpan(bytes.Length));
        Advance(bytes.Length);
    }

    public void WriteAscii(string text) => Advance(Encoding.ASCII.GetBytes(text, GetSpan(text.Length)));

    /// <summary>Writes a token, preceded by a space only if it would otherwise run into the previous one.</summary>
    public void WriteToken(string token)
    {
        Separate((byte)token[0]);
        WriteAscii(token);
    }

    /// <inheritdoc cref="WriteToken(string)"/>
    public void WriteToken(ReadOnlySpan<byte> token)
    {
        Separate(token[0]);
        WriteBytes(token);
    }

    /// <summary>Writes an operator of a page, which stands at the end of its line.</summary>
    public void WriteOperator(ReadOnlySpan<byte> name)
    {
        WriteToken(name);
        WriteBytes("\n"u8);
    }

    /// <summary>Writes a name such as "/Type". Characters with another meaning become "#20".</summary>
    public void WriteName(string name)
    {
        WriteBytes("/"u8);
        if (!name.AsSpan().ContainsAnyExcept(Plain))
        {
            WriteAscii(name);
            return;
        }
        foreach (var b in Encoding.UTF8.GetBytes(name))
        {
            if (b < 0x80 && Plain.Contains((char)b)) WriteBytes([b]);
            else
            {
                WriteBytes("#"u8);
                WriteHex([b]);
            }
        }
    }

    public void WriteInteger(long value)
    {
        Separate((byte)'0');
        value.TryFormat(GetSpan(LongestNumber), out var length, default, CultureInfo.InvariantCulture);
        Advance(length);
    }

    /// <summary>Writes a number with at most five decimals, never an exponent and never "-0".</summary>
    public void WriteReal(double value)
    {
        const double factor = 1e5, mostDigits = 1e15;
        if (!double.IsFinite(value)) throw PdfReal.NotFinite(value);
        var scaled = Math.Round(value * factor);
        if (Math.Abs(scaled) >= mostDigits)
        {
            // Such numbers only come from strange pictures.
            WriteToken(Math.Round(value, 5).ToString("0.0####", CultureInfo.InvariantCulture));
            return;
        }
        var rest = (long)Math.Abs(scaled);
        var (whole, decimals) = (rest / (long)factor, (int)(rest % (long)factor));
        Separate((byte)'0');
        if (scaled < 0) WriteBytes("-"u8);
        whole.TryFormat(GetSpan(LongestNumber), out var length, default, CultureInfo.InvariantCulture);
        Advance(length);
        // PDF/A allows larger numbers only with a decimal point, because they do not fit into 32 bits.
        if (decimals == 0 && whole <= int.MaxValue) return;
        var digits = GetSpan(LongestNumber);
        digits[0] = (byte)'.';
        length = 1;
        for (var place = (int)factor / 10; decimals > 0 || length == 1; place /= 10)
        {
            digits[length++] = (byte)('0' + decimals / place);
            decimals %= place;
        }
        Advance(length);
    }

    /// <summary>Writes bytes as pairs of digits, without brackets.</summary>
    public void WriteHex(ReadOnlySpan<byte> bytes)
    {
        Convert.TryToHexString(bytes, GetSpan(2 * bytes.Length), out var length);
        Advance(length);
    }

    public void FlushTo(Stream stream)
    {
        stream.Write(_buffer.AsSpan(0, _count));
        Flushed();
    }

    public async Task FlushToAsync(Stream stream, CancellationToken ct)
    {
        await stream.WriteAsync(Written, ct).ConfigureAwait(false);
        Flushed();
    }

    /// <summary>Forgets everything, so that the memory can be used for something else.</summary>
    public void Clear()
    {
        (_count, _hashed, _flushed, _last) = (0, 0, 0, (byte)'\n');
    }

    /// <summary>From now on, a hash of every byte is made. Only the file itself needs one.</summary>
    public void StartHash()
    {
        _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        _hashed = _count;
    }

    /// <summary>SHA-256 of every byte written since the start. More can be written afterwards, but is not part of it.</summary>
    public byte[] FinishHash()
    {
        if (_hash is null) throw new InvalidOperationException("There is no hash, or it is already finished.");
        HashNewBytes();
        var result = _hash.GetHashAndReset();
        _hash.Dispose();
        _hash = null;
        return result;
    }

    internal static bool IsRegular(byte b) => b > ' ' && b is not ((byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'/' or (byte)'%');

    private void Separate(byte next)
    {
        if (IsRegular(_last) && IsRegular(next)) WriteBytes(" "u8);
    }

    private void MakeRoom(int size)
    {
        if (_buffer.Length - _count >= Math.Max(size, 1)) return;
        var least = checked(_count + Math.Max(size, 1));
        Array.Resize(ref _buffer, (int)Math.Max(least, Math.Clamp(2L * _buffer.Length, SmallestBuffer, Array.MaxLength)));
    }

    private void Flushed()
    {
        HashNewBytes();
        _flushed += _count;
        (_count, _hashed) = (0, 0);
    }

    private void HashNewBytes()
    {
        _hash?.AppendData(_buffer.AsSpan(_hashed, _count - _hashed));
        _hashed = _count;
    }
}
