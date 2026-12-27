using System.Runtime.InteropServices;
using Folikon.Core.Fonts;

namespace Folikon.Tests.Shared;

/// <summary>
/// Source Sans, changed to draw some glyphs the way older fonts draw accented letters: with an
/// instruction that names a letter and an accent instead of an outline.
/// </summary>
internal static class ComposedLetters
{
    private const byte EndChar = 14;
    private const int DefaultWidthOperator = 20, NominalWidthOperator = 21;

    /// <summary>The letters and accents that can be parts, at their places in Adobe's Standard Encoding.</summary>
    public static IReadOnlyDictionary<char, byte> StandardEncoding { get; } = Encode(
        (33, "!\"#$%&’()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_‘abcdefghijklmnopqrstuvwxyz{|}~"),
        (161, "¡¢£⁄¥ƒ§¤'“«‹›ﬁﬂ"), (177, "–†‡·"), (182, "¶•‚„”»…‰"), (191, "¿"), (193, "`´ˆ˜¯˘˙¨"), (202, "˚¸"), (205, "˝˛ˇ—"),
        (225, "Æ"), (227, "ª"), (232, "ŁØŒº"), (241, "æ"), (245, "ı"), (248, "łøœß"));

    /// <summary>Characters that cannot be parts, and whose outlines are long enough to be replaced.</summary>
    public static IEnumerable<char> FreeTargets()
    {
        const int longestInstruction = 11;
        var font = SampleDocuments.LoadSourceSans();
        var outlines = CffFile.Parse(font.File.Require("CFF "));
        return from code in Enumerable.Range(0xC0, 0x2000)
               let glyph = font.GetGlyph(code)
               where glyph != 0 && !StandardEncoding.ContainsKey((char)code) && outlines.CharStrings[glyph].Length >= longestInstruction
               group (char)code by glyph into characters
               select characters.First();
    }

    public static FontFace Load(params (char Target, char Letter, char Accent, int X, int Y)[] composed) => FontFace.Load(Build(composed));

    public static byte[] Build(params (char Target, char Letter, char Accent, int X, int Y)[] composed)
    {
        var data = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fonts", "SourceSans3-Regular.otf"));
        var font = FontFace.Load(data);
        var outlines = CffFile.Parse(font.File.Require("CFF "));
        var settings = outlines.FontDictionaries[0].Private;
        int Setting(int which) => settings.FirstOrDefault(e => e.Operator == which).Numbers().FirstOrDefault();

        foreach (var (target, letter, accent, x, y) in composed)
        {
            var glyph = font.GetGlyph(target);
            var width = font.GetAdvance(glyph);
            int[] numbers = [x, y, StandardEncoding[letter], StandardEncoding[accent]];
            if (width != Setting(DefaultWidthOperator)) numbers = [width - Setting(NominalWidthOperator), .. numbers];
            byte[] instructions = [.. numbers.SelectMany(Compact), EndChar];

            // Anything after the end instruction is ignored, so the font keeps its size.
            if (!MemoryMarshal.TryGetArray(outlines.CharStrings.GetItem(glyph).Memory, out var place) || place.Count < instructions.Length)
                throw new ArgumentException($"The outline of '{target}' is too short to be replaced.");
            instructions.CopyTo(data, place.Offset);
        }
        return data;
    }

    private static byte[] Compact(int number) => number switch
    {
        >= -107 and <= 107 => [(byte)(number + 139)],
        >= 108 and <= 1131 => [(byte)((number - 108) / 256 + 247), (byte)(number - 108)],
        >= -1131 and <= -108 => [(byte)((-number - 108) / 256 + 251), (byte)(-number - 108)],
        _ => throw new ArgumentOutOfRangeException(nameof(number)),
    };

    private static Dictionary<char, byte> Encode(params (int First, string Characters)[] ranges) =>
        ranges.SelectMany(r => r.Characters.Select((c, i) => (c, Code: (byte)(r.First + i)))).ToDictionary(p => p.c, p => p.Code);
}
