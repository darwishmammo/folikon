using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Folikon.Core.Images;

/// <summary>Reads PNG files as described in the W3C recommendation, third edition. Animations show their first picture.</summary>
internal static class PngDecoder
{
    /// <summary>More pixels than any printed page can show. Without a limit, a small file could fill the memory.</summary>
    private const int MaxPixels = 50_000_000;

    private const int MaxProfileSize = 4 * 1024 * 1024;

    // Data cannot shrink to less than this part of its size.
    private const int MaxCompression = 1032;

    private enum ColorType { Gray = 0, Rgb = 2, Palette = 3, GrayAlpha = 4, RgbAlpha = 6 }

    private readonly record struct Header(int Width, int Height, int Bits, ColorType Type, bool IsInterlaced)
    {
        public int Samples => Type switch { ColorType.Rgb => 3, ColorType.GrayAlpha => 2, ColorType.RgbAlpha => 4, _ => 1 };

        public int RowSize(int width) => (int)(((long)width * Samples * Bits + 7) / 8);
    }

    public static bool IsPng(ReadOnlySpan<byte> file) => file.StartsWith((ReadOnlySpan<byte>)[0x89, (byte)'P', (byte)'N', (byte)'G']);

    public static (int Width, int Height, PixelData Pixels, byte[]? ColorProfile) Decode(ReadOnlySpan<byte> file)
    {
        const int signatureSize = 8;
        if (!file.StartsWith((ReadOnlySpan<byte>)[0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10])) throw Damaged("its first bytes were changed, probably by a transfer in text mode");

        Header? header = null;
        byte[] palette = [], transparency = [];
        byte[]? profile = null;
        var data = new MemoryStream();
        var isComplete = false;
        for (var at = signatureSize; !isComplete && at < file.Length;)
        {
            var (tag, content, isIntact, next) = ReadChunk(file, at);
            at = next;
            // Chunks with a small first letter are extras, without which the image can still be shown.
            if (!isIntact && char.IsAsciiLetterLower(tag[0])) continue;
            if (!isIntact) throw Damaged($"the checksum of its part '{tag}' is wrong");
            switch (tag)
            {
                case "IHDR": header = ReadHeader(content); break;
                case "PLTE": palette = content.ToArray(); break;
                case "tRNS": transparency = content.ToArray(); break;
                case "iCCP": profile = ReadProfile(content); break;
                case "IDAT": data.Write(content.Span); break;
                case "IEND": isComplete = true; break;
                default:
                    if (char.IsAsciiLetterUpper(tag[0])) throw Damaged($"its part '{tag}' is unknown");
                    break;
            }
            if (header is null) throw Damaged("it does not start with its size");
        }
        if (header is not { } known) throw Incomplete();
        if (known.Type == ColorType.Palette && (palette.Length == 0 || palette.Length % 3 != 0)) throw Damaged("its colour table is missing");

        var reader = new RowReader(known, palette, transparency);
        Unpack(known, data, reader);
        return (known.Width, known.Height, reader.Finish(), profile);
    }

    private static (string Tag, ReadOnlyMemory<byte> Content, bool IsIntact, int Next) ReadChunk(ReadOnlySpan<byte> file, int at)
    {
        const int frameSize = 12;
        if (file.Length - at < frameSize) throw Incomplete();
        var length = BinaryPrimitives.ReadUInt32BigEndian(file[at..]);
        if (length > file.Length - at - frameSize) throw Incomplete();
        var checkedPart = file.Slice(at + 4, 4 + (int)length);
        var end = at + 8 + (int)length;
        var tag = Encoding.Latin1.GetString(checkedPart[..4]);
        return (tag, checkedPart[4..].ToArray(), Checksum(checkedPart) == BinaryPrimitives.ReadUInt32BigEndian(file[end..]), end + 4);
    }

    private static Header ReadHeader(ReadOnlyMemory<byte> content)
    {
        var data = content.Span;
        if (data.Length != 13) throw Damaged("its header has the wrong length");
        uint width = BinaryPrimitives.ReadUInt32BigEndian(data), height = BinaryPrimitives.ReadUInt32BigEndian(data[4..]);
        int bits = data[8], type = data[9];
        if (width == 0 || height == 0) throw Damaged("it has no pixels");
        if ((ulong)width * height > MaxPixels)
            throw new ImageException($"The image has {width} × {height} pixels, which is more than the 50 million pixels Folikon accepts. Make it smaller; 300 pixels per inch are enough for print.");
        var isValid = type switch
        {
            0 => bits is 1 or 2 or 4 or 8 or 16,
            3 => bits is 1 or 2 or 4 or 8,
            2 or 4 or 6 => bits is 8 or 16,
            _ => false,
        };
        if (!isValid || data[10] != 0 || data[11] != 0 || data[12] > 1) throw Damaged("its header is not valid");
        return new((int)width, (int)height, bits, (ColorType)type, data[12] == 1);
    }

    /// <summary>A name, a zero, a zero for the compression method, and the compressed profile. Any problem gives an empty, invalid profile.</summary>
    private static byte[] ReadProfile(ReadOnlyMemory<byte> content)
    {
        var start = content.Span.IndexOf((byte)0) + 2;
        if (start < 2 || start > content.Length) return [];
        try
        {
            using var zlib = new ZLibStream(new MemoryStream(content[start..].ToArray()), CompressionMode.Decompress);
            var profile = new byte[(int)Math.Min(MaxProfileSize, (long)(content.Length - start) * MaxCompression)];
            return profile[..zlib.ReadAtLeast(profile, profile.Length, throwOnEndOfStream: false)];
        }
        catch (Exception e) when (e is InvalidDataException or IOException) { return []; }
    }

    private static void Unpack(Header header, MemoryStream data, RowReader reader)
    {
        // The seven passes of an interlaced image: where each starts and how far apart its pixels are.
        (int X, int Y, int StepX, int StepY)[] passes = header.IsInterlaced
            ? [(0, 0, 8, 8), (4, 0, 8, 8), (0, 4, 4, 8), (2, 0, 4, 4), (0, 2, 2, 4), (1, 0, 2, 2), (0, 1, 1, 2)]
            : [(0, 0, 1, 1)];
        var size = passes.Sum(p => (long)Count(header.Height, p.Y, p.StepY) * (header.RowSize(Count(header.Width, p.X, p.StepX)) + 1));
        if (data.Length * MaxCompression < size) throw Incomplete();

        data.Position = 0;
        using var zlib = new ZLibStream(data, CompressionMode.Decompress);
        reader.Start();
        var pixelSize = Math.Max(1, header.Samples * header.Bits / 8);
        try
        {
            foreach (var (x, y, stepX, stepY) in passes)
            {
                var (columns, rows) = (Count(header.Width, x, stepX), Count(header.Height, y, stepY));
                if (columns == 0) continue;
                // Each row starts with the number of its filter.
                byte[] previous = new byte[header.RowSize(columns)], current = new byte[previous.Length + 1];
                for (var row = 0; row < rows; row++)
                {
                    zlib.ReadExactly(current);
                    RemoveFilter(current[0], current.AsSpan(1), previous, pixelSize);
                    reader.Read(current.AsSpan(1), columns, (y + row * stepY) * header.Width + x, stepX);
                    current.AsSpan(1).CopyTo(previous);
                }
            }
        }
        catch (EndOfStreamException) { throw Incomplete(); }
        catch (Exception e) when (e is InvalidDataException or IOException) { throw Damaged("its pixels cannot be unpacked"); }

        static int Count(int size, int start, int step) => (size - start + step - 1) / step;
    }

    private static void RemoveFilter(byte filter, Span<byte> row, ReadOnlySpan<byte> above, int pixelSize)
    {
        for (var i = 0; i < row.Length; i++)
        {
            int left = i >= pixelSize ? row[i - pixelSize] : 0, up = above[i], corner = i >= pixelSize ? above[i - pixelSize] : 0;
            row[i] += (byte)(filter switch
            {
                0 => 0,
                1 => left,
                2 => up,
                3 => (left + up) / 2,
                4 => Closest(left, up, corner),
                _ => throw Damaged("it uses an unknown filter"),
            });
        }
    }

    /// <summary>The neighbour closest to the value that a straight colour gradient would give.</summary>
    private static int Closest(int left, int up, int corner)
    {
        int toLeft = Math.Abs(up - corner), toUp = Math.Abs(left - corner), toCorner = Math.Abs(left + up - 2 * corner);
        return toLeft <= toUp && toLeft <= toCorner ? left : toUp <= toCorner ? up : corner;
    }

    private static uint Checksum(ReadOnlySpan<byte> data)
    {
        var sum = uint.MaxValue;
        foreach (var b in data) sum = ChecksumTable[(byte)(sum ^ b)] ^ sum >> 8;
        return ~sum;
    }

    private static readonly uint[] ChecksumTable = [.. Enumerable.Range(0, 256).Select(i =>
    {
        var value = (uint)i;
        for (var bit = 0; bit < 8; bit++) value = (value & 1) != 0 ? 0xEDB88320 ^ value >> 1 : value >> 1;
        return value;
    })];

    private static ImageException Incomplete() => new("The PNG file is incomplete. Copy or download it again.");

    private static ImageException Damaged(string problem) => new($"The PNG file is damaged: {problem}. Copy or download it again, or save it again in an image editor.");

    /// <summary>Turns rows of any kind into 8-bit colours and transparency.</summary>
    private sealed class RowReader(Header header, byte[] palette, byte[] transparency)
    {
        private readonly bool _isGray = header.Type is ColorType.Gray or ColorType.GrayAlpha;
        private byte[] _colors = [], _alpha = [];

        public void Start()
        {
            var pixels = header.Width * header.Height;
            _colors = new byte[_isGray ? pixels : 3 * pixels];
            if (header.Type is ColorType.GrayAlpha or ColorType.RgbAlpha || transparency.Length > 0) _alpha = new byte[pixels];
        }

        /// <param name="row">The row without its filter.</param>
        /// <param name="columns">How many pixels it has.</param>
        /// <param name="target">The number of the first pixel in the image.</param>
        /// <param name="step">The distance from one pixel to the next.</param>
        public void Read(ReadOnlySpan<byte> row, int columns, int target, int step)
        {
            Span<int> samples = stackalloc int[4];
            samples = samples[..header.Samples];
            for (var column = 0; column < columns; column++, target += step)
            {
                for (var s = 0; s < samples.Length; s++) samples[s] = Sample(row, column * samples.Length + s);
                if (header.Type == ColorType.Palette) StorePaletteColor(samples[0], target);
                else StoreColor(samples, target);
            }
        }

        public PixelData Finish() => new(_isGray ? 1 : 3, _colors, _alpha.AsSpan().ContainsAnyExcept((byte)255) ? _alpha : null);

        private int Sample(ReadOnlySpan<byte> row, int index) => header.Bits switch
        {
            16 => row[2 * index] << 8 | row[2 * index + 1],
            8 => row[index],
            var bits => row[index * bits / 8] >> 8 - bits - index * bits % 8 & (1 << bits) - 1,
        };

        private void StorePaletteColor(int entry, int target)
        {
            if (3 * entry >= palette.Length) throw Damaged("it uses a colour that is not in its colour table");
            palette.AsSpan(3 * entry, 3).CopyTo(_colors.AsSpan(3 * target));
            if (_alpha.Length > 0) _alpha[target] = entry < transparency.Length ? transparency[entry] : (byte)255;
        }

        private void StoreColor(ReadOnlySpan<int> samples, int target)
        {
            var channels = _isGray ? 1 : 3;
            for (var c = 0; c < channels; c++) _colors[channels * target + c] = ToByte(samples[c]);
            if (samples.Length > channels) _alpha[target] = ToByte(samples[channels]);
            else if (_alpha.Length > 0) _alpha[target] = IsTransparent(samples) ? (byte)0 : (byte)255;
        }

        /// <summary>Images without real transparency can name one colour that is invisible.</summary>
        private bool IsTransparent(ReadOnlySpan<int> samples)
        {
            if (transparency.Length < 2 * samples.Length) return false;
            for (var s = 0; s < samples.Length; s++)
                if (BinaryPrimitives.ReadUInt16BigEndian(transparency.AsSpan(2 * s)) != samples[s]) return false;
            return true;
        }

        private byte ToByte(int sample) => (byte)(header.Bits == 16 ? sample >> 8 : sample * 255 / ((1 << header.Bits) - 1));
    }
}
