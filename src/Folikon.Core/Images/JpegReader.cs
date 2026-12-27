using System.Buffers.Binary;

namespace Folikon.Core.Images;

/// <summary>A JPEG file. PDF can hold its picture data as it is, so nothing is unpacked or lost.</summary>
/// <param name="File">The file without notes about camera, place or author.</param>
/// <param name="StoredWidth">The width before any rotation.</param>
/// <param name="StoredHeight">The height before any rotation.</param>
/// <param name="Channels">3 for colour or 1 for grey.</param>
/// <param name="Orientation">How to turn the picture, from 1 (not at all) to 8, as defined by EXIF.</param>
internal sealed record JpegData(ReadOnlyMemory<byte> File, int StoredWidth, int StoredHeight, int Channels, int Orientation)
{
    /// <summary>True if the picture is stored lying on its side.</summary>
    public bool IsOnItsSide => Orientation >= 5;

    /// <summary>True if the colours are stored as red, green and blue, which only some programs do.</summary>
    public bool HasPlainRgb { get; init; }
}

/// <summary>Finds out what a JPEG file contains, without unpacking the picture.</summary>
internal static class JpegReader
{
    private const byte Start = 0xD8, End = 0xD9, StartOfScan = 0xDA, FirstRestart = 0xD0, LastRestart = 0xD7, Standalone = 0x01,
        FirstNote = 0xE0, ExifNote = 0xE1, ProfileNote = 0xE2, AdobeNote = 0xEE, LastNote = 0xEF, Comment = 0xFE;

    public static bool IsJpeg(ReadOnlySpan<byte> file) => file.StartsWith((ReadOnlySpan<byte>)[0xFF, Start, 0xFF]);

    public static (JpegData Data, byte[]? ColorProfile) Read(ReadOnlySpan<byte> file)
    {
        var kept = new MemoryStream(file.Length);
        kept.Write(file[..2]);
        (int Width, int Height, int Channels, bool HasRgbNames)? frame = null;
        var orientation = 1;
        var hasColorNote = false;
        var profile = new SortedDictionary<int, byte[]>();
        var profileParts = 0;

        for (var at = 2; ;)
        {
            // Any number of FF bytes can stand before a marker.
            if (at >= file.Length) throw Incomplete();
            if (file[at] != 0xFF) throw Damaged("something other than a marker follows one of its parts");
            while (at + 1 < file.Length && file[at + 1] == 0xFF) at++;
            if (at + 1 >= file.Length) throw Incomplete();
            var marker = file[at + 1];
            if (marker == End)
            {
                kept.Write(file.Slice(at, 2));
                break;
            }
            if (marker is Standalone or (>= FirstRestart and <= LastRestart))
            {
                at += 2;
                continue;
            }

            if (at + 4 > file.Length) throw Incomplete();
            int length = BinaryPrimitives.ReadUInt16BigEndian(file[(at + 2)..]), next = at + 2 + length;
            if (length < 2) throw Damaged("one of its parts has no length");
            if (next > file.Length) throw Incomplete();
            var content = file[(at + 4)..next];
            switch (marker)
            {
                case ExifNote when content.StartsWith("Exif\0\0"u8):
                    orientation = ReadOrientation(content[6..]) ?? orientation;
                    break;
                case ProfileNote when content.StartsWith("ICC_PROFILE\0"u8) && content.Length > 14:
                    profile[content[12]] = content[14..].ToArray();
                    profileParts = content[13];
                    break;
                case FirstNote:
                case AdobeNote:
                    hasColorNote = true;
                    break;
                case >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC):
                    frame = ReadFrame(marker, content);
                    break;
            }
            if (marker == StartOfScan) next = SkipPictureData(file, next);
            // Notes can contain the place where a photo was taken. Only those that affect the colours are kept.
            if (marker is FirstNote or AdobeNote or not ((>= FirstNote and <= LastNote) or Comment)) kept.Write(file[at..next]);
            at = next;
        }

        if (frame is not { } known) throw Damaged("it does not state its size");
        var data = new JpegData(kept.ToArray(), known.Width, known.Height, known.Channels, orientation) { HasPlainRgb = known.HasRgbNames && !hasColorNote };
        return (data, profile.Count == 0 ? null : profile.Count == profileParts ? [.. profile.Values.SelectMany(p => p)] : []);
    }

    private static (int Width, int Height, int Channels, bool HasRgbNames) ReadFrame(byte kind, ReadOnlySpan<byte> content)
    {
        if (kind is 0xC3 or >= 0xC5 and not (0xC9 or 0xCA)) throw Unsuitable("is of the rare lossless or layered kind");
        if (kind is 0xC9 or 0xCA) throw Unsuitable("uses the rare arithmetic compression");
        if (content.Length < 6) throw Damaged("its header is too short");
        if (content[0] != 8) throw Unsuitable($"has {content[0]} bits for each colour, and PDF allows only 8");

        int height = BinaryPrimitives.ReadUInt16BigEndian(content[1..]), width = BinaryPrimitives.ReadUInt16BigEndian(content[3..]), channels = content[5];
        if (width == 0 || height == 0) throw Damaged("it has no pixels");
        if (channels == 4)
            throw new ImageException("The JPEG image has CMYK colours, which are meant for printing presses and look different on every screen. Save it as RGB.");
        if (channels is not (1 or 3) || content.Length < 6 + 3 * channels) throw Damaged("its colours are not described correctly");
        return (width, height, channels, channels == 3 && (content[6], content[9], content[12]) == ((byte)'R', (byte)'G', (byte)'B'));
    }

    /// <summary>In picture data, FF is followed by 0 or by the number of a restart point.</summary>
    private static int SkipPictureData(ReadOnlySpan<byte> file, int at)
    {
        while (true)
        {
            var step = file[at..].IndexOf((byte)0xFF);
            if (step < 0 || at + step + 1 >= file.Length) throw Incomplete();
            at += step;
            if (file[at + 1] is not (0 or (>= FirstRestart and <= LastRestart))) return at;
            at += 2;
        }
    }

    /// <summary>EXIF notes have the structure of a TIFF file. Returns null if there is nothing usable.</summary>
    private static int? ReadOrientation(ReadOnlySpan<byte> tiff)
    {
        const int orientationTag = 0x0112, entrySize = 12;
        if (tiff.Length < 8) return null;
        var isLittleEndian = tiff.StartsWith("II"u8);
        var directory = Number(tiff[4..], 4, isLittleEndian);
        if (directory + 2 > tiff.Length) return null;
        var count = Number(tiff[(int)directory..], 2, isLittleEndian);
        for (var i = 0; i < count; i++)
        {
            var entry = directory + 2 + i * entrySize;
            if (entry + entrySize > tiff.Length) return null;
            if (Number(tiff[(int)entry..], 2, isLittleEndian) != orientationTag) continue;
            return Number(tiff[(int)(entry + 8)..], 2, isLittleEndian) is >= 1 and <= 8 and var value ? (int)value : null;
        }
        return null;

        static long Number(ReadOnlySpan<byte> data, int size, bool isLittleEndian)
        {
            long value = 0;
            for (var i = 0; i < size; i++) value = value << 8 | data[isLittleEndian ? size - 1 - i : i];
            return value;
        }
    }

    private static ImageException Incomplete() => new("The JPEG file is incomplete. Copy or download it again.");

    private static ImageException Damaged(string problem) => new($"The JPEG file is damaged: {problem}. Copy or download it again, or save it again in an image editor.");

    private static ImageException Unsuitable(string reason) => new($"The JPEG image {reason}. Save it as an ordinary JPEG in an image editor.");
}
