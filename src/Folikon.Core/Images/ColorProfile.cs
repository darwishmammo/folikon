using System.Buffers.Binary;
using System.Text;

namespace Folikon.Core.Images;

/// <summary>ICC profiles say which colours the numbers in an image stand for.</summary>
internal static class ColorProfile
{
    private const string IgnoredCode = "FOL002";

    /// <summary>Returns the profile if PDF/A allows it. Otherwise reports the problem and returns null, which means sRGB.</summary>
    public static byte[]? Check(byte[]? profile, int channels, Action<Diagnostic>? report)
    {
        if (profile is null || IsUsable(profile, channels)) return profile;
        report?.Invoke(new(IgnoredCode, "The colour profile of an image is damaged or does not fit its colours, so it was ignored. The colours may look slightly different. Save the image again with the sRGB profile."));
        return null;
    }

    private static bool IsUsable(ReadOnlySpan<byte> profile, int channels)
    {
        const int headerSize = 128;
        if (profile.Length < headerSize || BinaryPrimitives.ReadUInt32BigEndian(profile) != profile.Length) return false;
        var isKnownVersion = profile[8] is 2 or 4;
        var isKnownKind = Tag(profile, 12) is "mntr" or "scnr" or "prtr" or "spac";
        return isKnownVersion && isKnownKind && Tag(profile, 16) == (channels == 1 ? "GRAY" : "RGB ") && Tag(profile, 36) == "acsp";
    }

    private static string Tag(ReadOnlySpan<byte> data, int at) => Encoding.Latin1.GetString(data.Slice(at, 4));
}
