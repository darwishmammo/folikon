using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Folikon.Core.Fonts;
using Folikon.Tests.Shared;
using HarfBuzzSharp;

namespace Folikon.Core.Tests.Fonts;

/// <summary>Older fonts draw é by naming two other glyphs, which the kind of CFF that Folikon writes cannot do.</summary>
public class CffAccentTests
{
    [Fact]
    public void Every_letter_and_accent_that_can_be_part_of_another_letter_keeps_its_size_and_place()
    {
        // Source Sans gives ƒ another name than the older fonts did, so no program can find it there.
        var parts = ComposedLetters.StandardEncoding.Keys.Where(c => c != 'ƒ').ToList();
        var targets = ComposedLetters.FreeTargets().Take(2 * parts.Count).ToList();
        Assert.Equal(2 * parts.Count, targets.Count);
        var composed = parts.SelectMany((part, i) => new[]
        {
            (Target: targets[2 * i], Letter: part, Accent: '´', X: 101 + i, Y: -20 - i),
            (Target: targets[2 * i + 1], Letter: 'e', Accent: part, X: -300, Y: 500),
        }).ToArray();
        var data = ComposedLetters.Build(composed);
        var face = FontFace.Load(data);
        var used = composed.Select(c => face.GetGlyph(c.Target)).ToHashSet();

        var outlines = CffSubsetter.Subset(face, used);
        var subset = TestFonts.WithTable(data, "CFF ", outlines);
        // HarfBuzz only reads outlines if the rest of the file mentions the same number of glyphs.
        BinaryPrimitives.WriteUInt16BigEndian(subset.AsSpan(TestFonts.Table(subset, "maxp").Offset + 4), (ushort)CffFile.Parse(new(outlines)).CharStrings.Count);

        var (expected, actual) = (Extents(data, used), Extents(subset, used));
        Assert.All(expected.Index(), e => Assert.True(e.Item == actual[e.Index],
            $"'{composed[e.Index].Letter}' with '{composed[e.Index].Accent}' should be {e.Item} but is {actual[e.Index]}."));
        // The reference really sees both parts: the accent makes the letter taller.
        Assert.True(expected[1].Top > Extents(TestFonts.SourceSans, [face.GetGlyph('e')])[0].Top);
    }

    /// <summary>The font has no glyph with the name of ƒ, and ß is itself composed here, which is not allowed.</summary>
    [Theory, InlineData('ƒ'), InlineData('ß')]
    public void A_letter_that_cannot_be_put_together_gives_an_error_that_names_the_font(char part)
    {
        var font = ComposedLetters.Load(('é', 'e', part, 0, 0), ('ß', 'a', '´', 0, 0));

        var error = Assert.Throws<FontException>(() => CffSubsetter.Subset(font, new HashSet<ushort> { font.GetGlyph('é') }));

        Assert.Contains("SourceSans3-Regular", error.Message);
        Assert.Contains("accented letter", error.Message);
    }

    /// <summary>Position and size of each glyph according to HarfBuzz.</summary>
    private static List<(int Left, int Top, int Width, int Height)> Extents(byte[] data, IEnumerable<ushort> glyphs)
    {
        var handle = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            using var blob = new Blob(handle.AddrOfPinnedObject(), data.Length, MemoryMode.ReadOnly);
            using var face = new Face(blob, 0);
            using var font = new Font(face);
            font.SetScale(1000, 1000);
            font.SetFunctionsOpenType();
            return [.. glyphs.Select(g =>
            {
                Assert.True(font.TryGetGlyphExtents(g, out var e), $"HarfBuzz cannot read glyph {g}.");
                return (e.XBearing, e.YBearing, e.Width, e.Height);
            })];
        }
        finally { handle.Free(); }
    }
}
