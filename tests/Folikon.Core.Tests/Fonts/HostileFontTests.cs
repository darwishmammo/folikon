using System.Buffers.Binary;
using Folikon.Core.Documents;
using Folikon.Core.Fonts;
using Folikon.Core.Text;
using Folikon.Tests.Shared;

namespace Folikon.Core.Tests.Fonts;

/// <summary>
/// Small font files that were built to keep a server busy or fill its memory. Services let customers
/// upload fonts, so such a file must give a result or a <see cref="FontException"/> quickly.
/// </summary>
public class HostileFontTests
{
    private const int Many = 0xFFFF, FewerThanMany = 30_000;
    private static readonly TimeSpan MaxTime = TimeSpan.FromSeconds(10);
    private const long MaxMemory = 512L * 1024 * 1024;

    private static readonly int A = DefaultFonts.Regular.GetGlyph('a');

    [Fact]
    public Task Many_layout_rules_that_each_cover_every_glyph()
    {
        byte[] everyGlyph = [.. Words(2, Many), .. Repeat(Many, 0, Many, 0)];
        return Refuses(() => Shape(WithLookup(1, [.. Words(1, 6, 0), .. everyGlyph])));
    }

    [Theory, InlineData(4), InlineData(5), InlineData(6)]
    public Task Many_layout_rules_that_almost_match(int lookupType)
    {
        var rule = lookupType switch
        {
            4 => Words(A, 2, Many),
            5 => Words(2, 0, Many),
            _ => Words(1, Many, 1, 0, 0),
        };
        byte[] sets = [.. Words(1, 8, 1, 14), .. Words(1, 1, A), .. Words(FewerThanMany), .. Repeat(FewerThanMany, 2 + 2 * FewerThanMany), .. rule];
        return Refuses(() => Shape(WithLookup(lookupType, sets)));
    }

    [Fact]
    public Task Many_lookups_that_share_a_long_list_of_rules()
    {
        const int lookups = 20_000, somewhere = 0x0100;
        byte[] list = [.. Words(lookups), .. Repeat(lookups, 2 + 2 * lookups), .. Words(1, 0, Many), .. Repeat(2 * Many, somewhere)];
        return Refuses(() => Shape(WithLayout(list, [.. Enumerable.Range(0, lookups)])));
    }

    [Fact]
    public Task A_script_that_names_a_long_feature_many_times() => Refuses(() =>
    {
        // The feature's list of lookups runs on through the script's list of features.
        byte[] table =
        [
            .. Words(1, 0, 24, 12, 10), .. Words(0),
            .. Words(1), .. "liga"u8, .. Words(8), .. Words(0, Many),
            .. Words(1), .. "DFLT"u8, .. Words(8), .. Words(4, 0), .. Words(0, Many, Many),
            .. new byte[4 * Many],
        ];
        Shape(TestFonts.WithTable(TestFonts.NotoRegular, "GSUB", table));
    });

    [Fact]
    public Task A_rule_that_removes_one_by_one_what_another_rule_multiplied()
    {
        const int copies = 64;
        byte[] multiply = [.. Words(2, 0, 1, 8), .. Words(1, 8, 1, 14), .. Words(1, 1, A), .. Words(copies), .. Repeat(copies, A)];
        byte[] remove = [.. Words(2, 0, 1, 8), .. Words(1, 8, 1, 14), .. Words(1, 1, A), .. Words(0)];
        byte[] list = [.. Words(2, 6, 6 + multiply.Length), .. multiply, .. remove];
        return Refuses(() => Shape(WithLayout(list, 0, 1), new string('a', 20_000)));
    }

    [Fact]
    public Task Many_lists_of_kerning_pairs() => Refuses(() =>
    {
        // Each list is only a header, which reads the next headers as its pairs.
        byte[] kerning = [.. Words(0, Many), .. Repeat(Many, 0, 14, 1, 1000, 0, 0, 0), .. new byte[6000]];
        Shape(TestFonts.WithTables(TestFonts.NotoRegular, ("GPOS", null), ("kern", kerning)), new string('a', 20_000));
    });

    [Fact]
    public Task Many_long_names() => Finishes(() =>
    {
        byte[] names = [.. Words(0, Many, 6), .. Repeat(Many, 3, 1, 0x409, 1, Many, 0)];
        Assert.InRange(FontFace.Load(TestFonts.WithTable(TestFonts.NotoRegular, "name", names)).FamilyName.Length, 1, 1000);
    });

    [Fact]
    public Task Many_glyphs_that_share_one_large_outline() => Refuses(() =>
    {
        // A glyph that is built from all others, which are the same data as itself.
        const int moreParts = 0x20, size = 4 * 1024 * 1024;
        var count = DefaultFonts.Regular.GlyphCount;
        var outlines = new byte[size];
        byte[] parts = [.. Words(0xFFFF, 0, 0, 0, 0), .. Enumerable.Range(0, count / 2).SelectMany(i => Words(moreParts, 2 * i, 0)), .. Words(0, 0, 0)];
        parts.CopyTo(outlines, 0);
        var places = new byte[4 * (count + 1)];
        for (var i = 1; i <= count; i += 2) BinaryPrimitives.WriteInt32BigEndian(places.AsSpan(4 * i), size);
        var font = TestFonts.WithTable(TestFonts.WithTable(TestFonts.NotoRegular, "glyf", outlines), "loca", places);
        BinaryPrimitives.WriteInt16BigEndian(font.AsSpan(TestFonts.Table(font, "head").Offset + 50), 1);

        TrueTypeSubsetter.Subset(FontFace.Load(font), new HashSet<ushort> { 0 });
    });

    [Fact]
    public Task A_collection_whose_tables_all_share_the_same_data() => Refuses(() =>
    {
        const int count = 10_000, size = 4 * 1024 * 1024;
        var font = TestFonts.WithEmbeddingRights(TestFonts.NotoRegular, 0x0100);
        int start = font.Length, original = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        byte[] records = [.. font.AsSpan(0, 4), .. Words(original + count, 0, 0, 0), .. font.AsSpan(12, 16 * original),
            .. Enumerable.Range(0, count).SelectMany(i => Words('A' << 8 | 'A', i, 0, 0, 0, 0, size >> 16, size & 0xFFFF))];
        byte[] collection = [.. font, .. records, .. new byte[size]];
        var file = new byte[16 + collection.Length];
        "ttcf"u8.CopyTo(file);
        file[5] = file[11] = 1;
        BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(12), 16 + start);
        collection.CopyTo(file, 16);
        for (var i = 0; i < original; i++)
        {
            var place = file.AsSpan(16 + start + 12 + 16 * i + 8);
            BinaryPrimitives.WriteInt32BigEndian(place, BinaryPrimitives.ReadInt32BigEndian(place) + 16);
        }

        TrueTypeSubsetter.WholeFont(FontFace.Load(file));
    });

    [Fact]
    public Task Many_cff_font_dictionaries_that_share_long_settings() => Refuses(() =>
        Subset(new TestCff { FontDictionaryCount = Many, Settings = Settings(48_000) }));

    [Fact]
    public Task Cff_settings_that_are_absurdly_long() => Refuses(() =>
        Subset(new TestCff { FontDictionaryCount = 200, Settings = Settings(4 * 1024 * 1024) }));

    [Fact]
    public Task Cff_font_dictionaries_with_the_same_subroutines_share_them_in_the_subset_too() => Finishes(() =>
    {
        var original = new TestCff { FontDictionaryCount = 200, Subroutines = [new byte[1024 * 1024]] }.Build();

        var subset = CffSubsetter.Subset(new FontData(original), new HashSet<ushort> { 1 });

        Assert.True(subset.Length < original.Length + 10_000, $"{subset.Length} bytes from {original.Length}");
        var font = CffFile.Parse(new(subset));
        Assert.Equal(200, font.FontDictionaries.Count);
        Assert.All(font.FontDictionaries, d => Assert.Equal(1024 * 1024, d.LocalSubroutines[0].Length));
    });

    [Fact]
    public Task Cff_subroutines_that_overlap() => Refuses(() =>
        Subset(new TestCff { FontDictionaryCount = 200, Subroutines = [new byte[4 * 1024 * 1024]], OverlappingSubroutines = true }));

    [Fact]
    public Task Cff_glyphs_that_share_one_large_outline() => Refuses(() =>
    {
        const int size = 4 * 1024 * 1024, count = 2000;
        var font = new TestCff { CharStrings = TestCff.Index(count, i => i % 2 == 0 ? 0 : size, new byte[size]) };
        CffSubsetter.Subset(new FontData(font.Build()), Enumerable.Range(0, count / 2).Select(i => (ushort)(2 * i)).ToHashSet());
    });

    [Fact]
    public Task A_cff_font_with_a_long_list_of_which_glyph_uses_which_settings() => Finishes(() =>
    {
        byte[] select = [3, .. Words(Many), .. new byte[3 * Many], .. Words(Many)];
        var font = new TestCff { CharStrings = TestCff.Index(Many, i => i, Enumerable.Repeat(TestCff.EndChar, Many).ToArray()), FontSelect = select };
        CffSubsetter.Subset(new FontData(font.Build()), new HashSet<ushort> { Many - 1 });
    });

    [Fact]
    public Task A_composed_cff_letter_whose_drawing_instructions_call_each_other_many_times() => Refuses(() =>
    {
        const byte zero = 139, lineTo = 5, callGlobal = 29, endOfSubroutine = 11, firstSubroutine = 32, letterE = 139 + 101, acute = 194;
        var subroutines = Enumerable.Range(0, 9).Select(level => level == 0
            ? new byte[] { zero, zero, lineTo, endOfSubroutine }
            : [.. Enumerable.Repeat(new[] { (byte)(firstSubroutine + level - 1), callGlobal }, 20).SelectMany(b => b), endOfSubroutine]).ToArray();
        byte[][] glyphs =
        [
            [TestCff.EndChar], [firstSubroutine + 8, callGlobal, TestCff.EndChar], [TestCff.EndChar],
            [zero, zero, letterE, 28, 0, acute, TestCff.EndChar],
        ];
        const int nameOfE = 70, nameOfAcute = 125, nameOfEAcute = 176;
        CffSubsetter.Subset(new FontData(TestCff.WithNames(glyphs, [nameOfE, nameOfAcute, nameOfEAcute], subroutines)), new HashSet<ushort> { 3 });
    });

    private static Task Refuses(Action action) => Finishes(() => Assert.Throws<FontException>(action));

    private static async Task Finishes(Action action)
    {
        long memory = 0;
        await Task.Run(() =>
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            action();
            memory = GC.GetAllocatedBytesForCurrentThread() - before;
        }).WaitAsync(MaxTime, TestContext.Current.CancellationToken);
        Assert.True(memory < MaxMemory, $"Used {memory / 1024 / 1024} MB.");
    }

    private static void Shape(byte[] font, string text = "aa") => new OpenTypeShaper().Shape(text, FontFace.Load(font), "en", TextDirection.LeftToRight);

    private static void Subset(TestCff font) => CffSubsetter.Subset(new FontData(font.Build()), new HashSet<ushort> { 1 });

    private static byte[] Settings(int size)
    {
        const byte zero = 139, defaultWidth = 20;
        var settings = new byte[size];
        for (var i = 0; i < size; i++) settings[i] = i % 2 == 0 ? zero : defaultWidth;
        return settings;
    }

    /// <summary>A font with one lookup, whose rules are all the same data.</summary>
    private static byte[] WithLookup(int type, byte[] rule) =>
        WithLayout([.. Words(1, 4), .. Words(type, 0, FewerThanMany), .. Repeat(FewerThanMany, 6 + 2 * FewerThanMany), .. rule], 0);

    /// <summary>A font with one feature, which is used for every script.</summary>
    private static byte[] WithLayout(byte[] lookupList, params int[] lookups)
    {
        byte[] scripts = [.. Words(1), .. "DFLT"u8, .. Words(8), .. Words(4, 0), .. Words(0, Many, 1, 0)];
        byte[] features = [.. Words(1), .. "liga"u8, .. Words(8), .. Words(0, lookups.Length), .. Words(lookups)];
        const int header = 10;
        byte[] table = [.. Words(1, 0, header, header + scripts.Length, header + scripts.Length + features.Length), .. scripts, .. features, .. lookupList];
        return TestFonts.WithTable(TestFonts.NotoRegular, "GSUB", table);
    }

    private static byte[] Repeat(int count, params int[] values) => [.. Enumerable.Repeat(Words(values), count).SelectMany(w => w)];

    internal static byte[] Words(params int[] values)
    {
        var bytes = new byte[2 * values.Length];
        for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(2 * i), (ushort)values[i]);
        return bytes;
    }
}
