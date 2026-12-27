using System.Globalization;
using Folikon.Core.Documents;

namespace Folikon;

/// <summary>A colour in sRGB, as used on screens and on the web.</summary>
/// <param name="R">Red, from 0 to 255.</param>
/// <param name="G">Green, from 0 to 255.</param>
/// <param name="B">Blue, from 0 to 255.</param>
public readonly record struct Color(byte R, byte G, byte B)
{
    /// <summary>Reads a colour as written on the web.</summary>
    /// <param name="hex">Six or three hexadecimal digits, with or without #, such as "#1F4E79" or "#fa0".</param>
    public static Color FromHex(string hex)
    {
        ArgumentNullException.ThrowIfNull(hex);
        var digits = hex.TrimStart('#');
        if (digits.Length == 3) digits = string.Concat(digits.Select(d => new string(d, 2)));
        return digits.Length == 6 && uint.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value)
            ? new((byte)(value >> 16), (byte)(value >> 8), (byte)value)
            : throw new FormatException($"'{hex}' is not a colour. Write it with six hexadecimal digits, such as \"#1F4E79\".");
    }

    internal RgbColor Rgb => new(R, G, B);
}
