using System.Diagnostics;
using Folikon.Core.Images;

namespace Folikon.Core.Tests.Images;

public class JpegTests
{
    [Theory, InlineData(0xC0), InlineData(0xC1), InlineData(0xC2)]
    public void Reads_size_and_colours(byte frame)
    {
        var image = RasterImage.Load(TestImages.BuildJpeg(300, 200, frame: frame));

        Assert.Equal((300, 200, 3), (image.Width, image.Height, image.Jpeg!.Channels));
        Assert.Null(image.Pixels);
        Assert.Equal(1, RasterImage.Load(TestImages.BuildJpeg(channels: 1)).Jpeg!.Channels);
    }

    [Theory, InlineData(1, 40, 20), InlineData(2, 40, 20), InlineData(3, 40, 20), InlineData(4, 40, 20),
        InlineData(5, 20, 40), InlineData(6, 20, 40), InlineData(7, 20, 40), InlineData(8, 20, 40), InlineData(0, 40, 20), InlineData(9, 40, 20)]
    public void The_size_is_the_one_that_is_shown(int orientation, int width, int height)
    {
        foreach (var isLittleEndian in new[] { true, false })
        {
            var image = RasterImage.Load(TestImages.BuildJpeg(segments: TestImages.Orientation(orientation, isLittleEndian)));

            Assert.Equal((width, height), (image.Width, image.Height));
            Assert.Equal((40, 20, orientation is 0 or 9 ? 1 : orientation), (image.Jpeg!.StoredWidth, image.Jpeg.StoredHeight, image.Jpeg.Orientation));
        }
    }

    /// <summary>Phones note where a photo was taken. That must not reach the reader of an invoice.</summary>
    [Fact]
    public void Leaves_out_notes_but_keeps_the_picture_exactly()
    {
        var marker = TestImages.Segment(0xEE, [.. "Adobe"u8, 0, 100, 0, 0, 0, 0, 1]);
        byte[] file = [.. TestImages.BuildJpeg(segments: [TestImages.Orientation(6, true), marker, TestImages.Segment(0xFE, "Comment"u8.ToArray()),
            TestImages.Segment(0xE1, "http://ns.adobe.com/xap/1.0/\0"u8.ToArray())]), .. "a video that belongs to the photo"u8];

        Assert.Equal(TestImages.BuildJpeg(segments: marker), RasterImage.Load(file).Jpeg!.File.ToArray());
        Assert.Equal(TestImages.BuildJpeg(), RasterImage.Load(TestImages.BuildJpeg()).Jpeg!.File.ToArray());
    }

    [Fact]
    public void Joins_a_colour_profile_from_its_parts()
    {
        var profile = TestImages.ColorProfile();
        byte[] Part(int number, int count, byte[] content) => TestImages.Segment(0xE2, [.. "ICC_PROFILE\0"u8, (byte)number, (byte)count, .. content]);
        var reported = new List<Diagnostic>();

        Assert.Equal(profile, RasterImage.Load(TestImages.BuildJpeg(segments: [Part(2, 2, profile[120..]), Part(1, 2, profile[..120])]), reported.Add).ColorProfile);
        Assert.Empty(reported);
        Assert.Null(RasterImage.Load(TestImages.BuildJpeg(segments: Part(1, 2, profile[..120])), reported.Add).ColorProfile);
        Assert.Equal("FOL002", Assert.Single(reported).Code);
    }

    [Fact]
    public void Explains_what_to_do_with_an_unsuitable_jpeg()
    {
        AssertRefused(TestImages.BuildJpeg(channels: 4), "CMYK", "Save it as RGB");
        AssertRefused(TestImages.BuildJpeg(bits: 12), "12 bits");
        AssertRefused(TestImages.BuildJpeg(frame: 0xC3), "lossless");
        AssertRefused(TestImages.BuildJpeg(frame: 0xC9), "arithmetic");
        AssertRefused(TestImages.BuildJpeg()[..^2], "incomplete");
        AssertRefused(TestImages.BuildJpeg()[..30], "incomplete");
        AssertRefused(TestImages.BuildJpeg(width: 0), "damaged");
        AssertRefused(TestImages.BuildJpeg(channels: 2), "damaged");

        static void AssertRefused(byte[] file, params string[] reasons)
        {
            var message = Assert.Throws<ImageException>(() => RasterImage.Load(file)).Message;
            Assert.All(reasons, reason => Assert.Contains(reason, message));
        }
    }

    [Fact]
    public void Damaged_files_load_or_throw_quickly()
    {
        byte[] original = TestImages.BuildJpeg(segments: [TestImages.Orientation(6, false), TestImages.Segment(0xE2, [.. "ICC_PROFILE\0"u8, 1, 1, .. TestImages.ColorProfile()])]);
        var clock = Stopwatch.StartNew();
        for (var length = 0; length < original.Length; length++) Try(original[..length]);
        var random = new Random(1);
        for (var i = 0; i < 5000; i++)
        {
            var damaged = (byte[])original.Clone();
            for (var n = 0; n < 5; n++) damaged[random.Next(2, damaged.Length)] = (byte)random.Next(256);
            Try(damaged);
        }
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"Took {clock.Elapsed}.");

        static void Try(byte[] data)
        {
            try { RasterImage.Load(data); }
            catch (ImageException) { }
        }
    }
}
