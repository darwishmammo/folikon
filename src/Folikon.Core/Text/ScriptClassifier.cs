using System.Globalization;
using System.Text;

namespace Folikon.Core.Text;

/// <summary>Writing systems. The numbers match the generated table in <see cref="UnicodeData"/>.</summary>
internal enum TextScript { Common, Latin, Greek, Cyrillic, Unsupported }

internal static class ScriptClassifier
{
    public static TextScript Classify(Rune rune)
    {
        if (rune.IsAscii) return char.IsAsciiLetter((char)rune.Value) ? TextScript.Latin : TextScript.Common;
        var row = FindRange(UnicodeData.Scripts, 3, rune.Value);
        return row < 0 ? TextScript.Unsupported : (TextScript)UnicodeData.Scripts[row + 2];
    }

    /// <summary>True for characters that are invisible by default, such as soft hyphens and joiners.</summary>
    public static bool IsIgnorable(Rune rune) => !rune.IsAscii && FindRange(UnicodeData.Ignorable, 2, rune.Value) >= 0;

    /// <summary>False for private-use characters and for the code points that Unicode will never give a meaning.</summary>
    public static bool HasPublicMeaning(Rune rune) => (rune.Value & 0xFFFE) != 0xFFFE && rune.Value is not (>= 0xFDD0 and <= 0xFDEF)
        && Rune.GetUnicodeCategory(rune) != UnicodeCategory.PrivateUse;

    /// <summary>True for accents and other marks that belong to the character before them.</summary>
    public static bool IsMark(int codePoint) => codePoint > 0x7F && CharUnicodeInfo.GetUnicodeCategory(codePoint)
        is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;

    /// <summary>Finds the row whose first two values enclose the given one, or -1.</summary>
    internal static int FindRange(ReadOnlySpan<int> table, int rowSize, int value)
    {
        int low = 0, high = table.Length / rowSize - 1;
        while (low <= high)
        {
            var middle = (low + high) / 2;
            if (value < table[middle * rowSize]) high = middle - 1;
            else if (value > table[middle * rowSize + 1]) low = middle + 1;
            else return middle * rowSize;
        }
        return -1;
    }
}
