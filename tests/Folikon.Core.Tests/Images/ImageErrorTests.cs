using System.Diagnostics;
using System.Text;
using Folikon.Core.Images;

namespace Folikon.Core.Tests.Images;

public class ImageErrorTests
{
    private readonly List<Diagnostic> _reported = [];

    [Fact]
    public void Refuses_every_damaged_image_of_the_png_suite()
    {
        var files = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "images"), "x*.png");
        Assert.Equal(14, files.Length);
        Assert.All(files, file => Assert.Throws<ImageException>(() => RasterImage.Load(File.ReadAllBytes(file))));
    }

    [Theory, InlineData("basi6a08"), InlineData("basn3p04"), InlineData("tbgn3p08")]
    public void Damaged_images_load_or_throw_quickly(string name)
    {
        var original = TestImages.Png(name);
        var clock = Stopwatch.StartNew();
        for (var length = 0; length < original.Length; length++) Try(original[..length]);
        var random = new Random(1);
        for (var i = 0; i < 500; i++)
        {
            var damaged = (byte[])original.Clone();
            for (var n = 0; n < 5; n++) damaged[random.Next(8, damaged.Length)] = (byte)random.Next(256);
            Try(damaged);
            Try(TestImages.RepairChecksums(damaged));
        }
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"Took {clock.Elapsed}.");

        static void Try(byte[] data)
        {
            try { RasterImage.Load(data); }
            catch (ImageException) { }
        }
    }

    [Fact]
    public void Refuses_an_image_that_would_unpack_to_gigabytes()
    {
        AssertRefused(TestImages.BuildPng(60_000, 60_000, 2, new byte[100]), "50 million pixels");
        // Below the limit, but there is far too little data for so many pixels.
        AssertRefused(TestImages.BuildPng(7_000, 7_000, 2, new byte[100]), "incomplete");

        static void AssertRefused(byte[] png, string reason)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            Assert.Contains(reason, Assert.Throws<ImageException>(() => RasterImage.Load(png)).Message);
            Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 10_000_000);
        }
    }

    [Theory, InlineData("GIF89a......", "GIF"), InlineData("RIFF\0\0\0\0WEBPVP8 ", "WebP"), InlineData("BM..........", "BMP"), InlineData("II*\0........", "TIFF"),
        InlineData("MM\0*........", "TIFF"), InlineData("\0\0\0\u0018ftypheic....", "HEIC"), InlineData("\0\0\0\u0018ftypavif....", "AVIF"),
        InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"/>", "SVG"), InlineData("\u00EF\u00BB\u00BF<?xml version=\"1.0\"?>\n<!-- a -->\n<svg/>", "SVG"), InlineData("%PDF-1.7 ....", "PDF")]
    public void Names_the_format_it_was_given(string content, string format)
    {
        var message = Assert.Throws<ImageException>(() => RasterImage.Load(Encoding.Latin1.GetBytes(content))).Message;

        Assert.Contains($" {format} ", message);
        Assert.Contains("Convert it to PNG or JPEG", message);
    }

    [Fact]
    public void Explains_that_other_data_is_not_an_image()
    {
        Assert.Contains("not an image", Assert.Throws<ImageException>(() => RasterImage.Load("Hello, this is text."u8.ToArray())).Message);
        Assert.Contains("empty", Assert.Throws<ImageException>(() => RasterImage.Load(Array.Empty<byte>())).Message);
    }

    [Fact]
    public void Keeps_a_valid_colour_profile_and_reports_a_broken_one()
    {
        var profile = TestImages.ColorProfile();
        Assert.Equal(profile, Load(profile));
        Assert.Equal(TestImages.ColorProfile(version: 4, kind: "scnr"), Load(TestImages.ColorProfile(version: 4, kind: "scnr")));
        Assert.Empty(_reported);

        byte[][] broken = [profile[..150], TestImages.ColorProfile(colors: "GRAY"), TestImages.ColorProfile(colors: "CMYK"), TestImages.ColorProfile(kind: "link"),
            TestImages.ColorProfile(version: 5), [.. profile[..36], .. new byte[164]], []];
        foreach (var (i, data) in broken.Index())
        {
            Assert.Null(Load(data));
            Assert.Equal(i + 1, _reported.Count);
            Assert.Equal("FOL002", _reported[i].Code);
        }

        byte[]? Load(byte[] data) => RasterImage.Load(
            TestImages.BuildPng(1, 1, 2, [0, 10, 20, 30], ("iCCP", [.. "Name\0\0"u8, .. TestImages.Compress(data)])), _reported.Add).ColorProfile;
    }

    [Fact]
    public void Full_opacity_is_not_stored()
    {
        Assert.Null(RasterImage.Load(TestImages.BuildPng(1, 1, 6, [0, 1, 2, 3, 255])).Pixels!.Alpha);
        Assert.Equal([254], RasterImage.Load(TestImages.BuildPng(1, 1, 6, [0, 1, 2, 3, 254])).Pixels!.Alpha);
    }

    [Fact]
    public void Equal_files_have_equal_hashes()
    {
        Assert.Equal(RasterImage.Load(TestImages.Png("basn2c08")).ContentHash, RasterImage.Load(TestImages.Png("basn2c08")).ContentHash);
        Assert.NotEqual(RasterImage.Load(TestImages.Png("basn2c08")).ContentHash, RasterImage.Load(TestImages.Png("basi2c08")).ContentHash);
    }
}
