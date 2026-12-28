using System.Buffers.Binary;
using System.Text;
using Folikon.Core.Fonts;

namespace Folikon.Core.Tests.Fonts;

public sealed class InstalledFontTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("folikon").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Finds_the_four_styles_of_a_family()
    {
        // The names of the files say nothing, and fonts can be in folders inside of folders.
        Directory.CreateDirectory(Path.Combine(_folder, "a", "b"));
        Copy("NotoSans-Bold.ttf", "1.ttf");
        Copy("NotoSans-Regular.ttf", "a/2.TTF");
        Copy("NotoSans-BoldItalic.ttf", "a/b/3.ttf");
        Copy("NotoSans-Italic.ttf", "4.ttf");
        Copy("SourceSans3-Regular.otf", "5.otf");
        foreach (var name in new[] { "Noto Sans", "noto sans", " NOTO SANS " })
        {
            var family = Find(name);
            Assert.Equal(["2.TTF", "1.ttf", "4.ttf", "3.ttf"], new[] { family!.Regular, family.Bold, family.Italic, family.BoldItalic }.Select(f => Path.GetFileName(f!.Path)));
        }
        var other = Find("Source Sans 3");
        Assert.Equal("5.otf", Path.GetFileName(other!.Regular.Path));
        Assert.Null(other.Bold ?? other.Italic ?? other.BoldItalic);
        Assert.Null(Find("Noto"));
    }

    /// <summary>Large families have more than four styles. New names (16 and 17) group all of them, old ones (1 and 2) only four.</summary>
    [Fact]
    public void Chooses_the_usual_styles_of_large_families()
    {
        Write("light", 300, false, (1, "Test Light"), (2, "Regular"), (16, "Test"), (17, "Light"));
        Write("regular", 400, false, (1, "Test"), (2, "Regular"));
        Write("narrow", 400, false, 3, (1, "Test Narrow"), (2, "Regular"), (16, "Test"), (17, "Condensed"));
        Write("semibold", 600, false, (1, "Test SemiBold"), (2, "Regular"), (16, "Test"), (17, "SemiBold"));
        Write("bold", 700, false, (1, "Test"), (2, "Bold"));
        Write("black", 900, false, (1, "Test Black"), (2, "Regular"), (16, "Test"), (17, "Black"));
        Write("light-italic", 300, true, (1, "Test Light"), (2, "Italic"), (16, "Test"), (17, "Light Italic"));
        Assert.Equal("regular bold light-italic -", Show(Find("Test")));
        Assert.Equal("light - light-italic -", Show(Find("Test Light")));
        Assert.Equal("semibold - - -", Show(Find("Test SemiBold")));
        Assert.Equal("narrow - - -", Show(Find("Test Narrow")));

        static string Show(FontFiles? files) => string.Join(" ", new[] { files!.Regular, files.Bold, files.Italic, files.BoldItalic }.Select(f => f is null ? "-" : Path.GetFileNameWithoutExtension(f.Path)));
    }

    [Fact]
    public void Fonts_in_collections_work()
    {
        var fonts = new[] { "NotoSans-Regular.ttf", "NotoSans-Bold.ttf" }.Select(f => File.ReadAllBytes(Source(f))).ToList();
        File.WriteAllBytes(Path.Combine(_folder, "both.ttc"), Collection(fonts));
        var family = Find("Noto Sans");
        Assert.Equal((0, 1), (family!.Regular.Index, family.Bold!.Index));
        Assert.Equal(700, FontFace.Load(File.ReadAllBytes(family.Bold.Path), family.Bold.Index).Weight);
    }

    [Fact]
    public void Damaged_files_among_the_fonts_are_skipped()
    {
        Copy("NotoSans-Regular.ttf", "good.ttf");
        var font = File.ReadAllBytes(Source("NotoSans-Regular.ttf"));
        File.WriteAllBytes(Path.Combine(_folder, "empty.ttf"), []);
        File.WriteAllBytes(Path.Combine(_folder, "short.ttf"), font[..100]);
        File.WriteAllText(Path.Combine(_folder, "text.otf"), "This is not a font.");
        File.WriteAllBytes(Path.Combine(_folder, "web.ttf"), Encoding.ASCII.GetBytes("wOF2" + new string(' ', 100)));
        var random = new Random(1);
        for (var i = 0; i < 100; i++)
        {
            var copy = (byte[])font[..4000].Clone();
            for (var j = 0; j < 20; j++) copy[random.Next(400)] = (byte)random.Next(256);
            File.WriteAllBytes(Path.Combine(_folder, $"damaged-{i}.{(i % 2 == 0 ? "ttf" : "ttc")}"), copy);
        }
        // Another program is writing this one.
        using var locked = new FileStream(Path.Combine(_folder, "locked.ttf"), FileMode.Create, FileAccess.Write, FileShare.None);
        Assert.Equal("good.ttf", Path.GetFileName(Find("Noto Sans")!.Regular.Path));
        Assert.Empty(InstalledFonts.Read([Path.Combine(_folder, "missing"), "", "\0"]));
    }

    [Fact]
    public void Similar_names_are_found()
    {
        string[] names = ["Arial", "Noto Sans Mono", "Noto Sans", "Segoe UI"];
        Assert.Equal(["Noto Sans"], Suggestions.For("Notto Sans", names));
        Assert.Equal(["Segoe UI"], Suggestions.For("segoeui", names));
        Assert.Empty(Suggestions.For("Comic", names));
    }

    [Fact]
    public void Reads_all_fonts_of_this_computer_quickly()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var fonts = InstalledFonts.OfThisComputer;
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"Took {clock.Elapsed} for {fonts.Count} fonts.");
        TestContext.Current.TestOutputHelper!.WriteLine($"{fonts.Count} fonts in {clock.ElapsedMilliseconds} ms");
        Assert.All(fonts, f => Assert.False(string.IsNullOrWhiteSpace(f.Family) || f.Family.Contains('\0')));
    }

    [Fact]
    public void Knows_the_folders_of_this_computer()
    {
        var folders = InstalledFonts.SystemFolders;
        Assert.NotEmpty(folders);
        Assert.All(folders, f => Assert.True(Path.IsPathFullyQualified(f), f));
        if (OperatingSystem.IsWindows()) Assert.Contains(folders, f => Directory.Exists(f));
    }

    private FontFiles? Find(string name) => InstalledFonts.Find(name, InstalledFonts.Read([_folder]));

    private static string Source(string name) => Path.Combine(AppContext.BaseDirectory, "fonts", name);

    private void Copy(string source, string target) => File.Copy(Source(source), Path.Combine(_folder, target));

    private void Write(string file, int weight, bool isItalic, params (int Id, string Text)[] names) => Write(file, weight, isItalic, 5, names);

    /// <summary>A file with only the tables that say what a font is called.</summary>
    private void Write(string file, int weight, bool isItalic, int width, params (int Id, string Text)[] names)
    {
        var texts = names.Select(n => Encoding.BigEndianUnicode.GetBytes(n.Text)).ToList();
        var table = new byte[6 + 12 * names.Length + texts.Sum(t => t.Length)];
        Put(table, 2, names.Length);
        Put(table, 4, 6 + 12 * names.Length);
        var offset = 0;
        for (var i = 0; i < names.Length; i++)
        {
            foreach (var (j, value) in new[] { 3, 1, 0x409, names[i].Id, texts[i].Length, offset }.Index()) Put(table, 6 + 12 * i + 2 * j, value);
            texts[i].CopyTo(table, 6 + 12 * names.Length + offset);
            offset += texts[i].Length;
        }
        var os2 = new byte[96];
        Put(os2, 4, weight);
        Put(os2, 6, width);
        Put(os2, 62, isItalic ? 1 : 0);

        var result = new byte[12 + 32 + os2.Length + table.Length];
        Put(result, 0, 1);
        Put(result, 4, 2);
        foreach (var (i, (tag, start, content)) in new[] { ("OS/2", 44, os2), ("name", 44 + os2.Length, table) }.Index())
        {
            Encoding.ASCII.GetBytes(tag).CopyTo(result, 12 + 16 * i);
            BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(12 + 16 * i + 8), start);
            BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(12 + 16 * i + 12), content.Length);
            content.CopyTo(result, start);
        }
        File.WriteAllBytes(Path.Combine(_folder, file + ".ttf"), result);

        static void Put(byte[] target, int position, int value) => BinaryPrimitives.WriteUInt16BigEndian(target.AsSpan(position), (ushort)value);
    }

    /// <summary>Puts several fonts into one file, whose tables then have other places.</summary>
    private static byte[] Collection(List<byte[]> fonts)
    {
        var (header, body) = (12 + 4 * fonts.Count, new MemoryStream());
        body.Write(new byte[header]);
        var starts = new List<int>();
        foreach (var font in fonts)
        {
            var start = (int)body.Length;
            starts.Add(start);
            var copy = (byte[])font.Clone();
            for (var i = 0; i < BinaryPrimitives.ReadUInt16BigEndian(copy.AsSpan(4)); i++)
            {
                var place = copy.AsSpan(12 + 16 * i + 8, 4);
                BinaryPrimitives.WriteInt32BigEndian(place, BinaryPrimitives.ReadInt32BigEndian(place) + start);
            }
            body.Write(copy);
        }
        var result = body.ToArray();
        "ttcf"u8.CopyTo(result);
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(4), 0x10000);
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(8), fonts.Count);
        foreach (var (i, start) in starts.Index()) BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(12 + 4 * i), start);
        return result;
    }
}
