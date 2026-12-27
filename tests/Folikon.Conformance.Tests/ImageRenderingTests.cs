using Folikon.Core.Documents;
using Folikon.Core.Images;
using Folikon.Core.Tests.Images;
using Folikon.Tests.Shared;
using PDFtoImage;
using SkiaSharp;

namespace Folikon.Conformance.Tests;

public class ImageRenderingTests
{
    private static readonly SKColor Red = new(255, 0, 0), Green = new(0, 255, 0), Blue = new(0, 0, 255), Yellow = new(255, 255, 0);

    /// <summary>
    /// The stored picture has red and green in its first row, blue and yellow in its last. The table says where
    /// they must appear (top left, top right, bottom left, bottom right). It comes from the EXIF definition: for
    /// example, 6 means that the first row is the right side and the first column is the top.
    /// </summary>
    [Theory, InlineData(1, "RGBY"), InlineData(2, "GRYB"), InlineData(3, "YBGR"), InlineData(4, "BYRG"),
        InlineData(5, "RBGY"), InlineData(6, "BRYG"), InlineData(7, "YGBR"), InlineData(8, "GYRB")]
    public void Photos_appear_upright_whatever_their_rotation_note(int orientation, string expected)
    {
        foreach (var isLittleEndian in new[] { true, false })
        {
            var photo = FourColors();
            var image = RasterImage.Load((byte[])[.. photo[..2], .. TestImages.Orientation(orientation, isLittleEndian), .. photo[2..]]);

            using var page = Render(200, 200, p => p.DrawImage(null, image, 20, 30, image.Width, image.Height));

            var corners = new[] { (0.25, 0.25), (0.75, 0.25), (0.25, 0.75), (0.75, 0.75) }
                .Select(c => page.GetPixel((int)(20 + c.Item1 * image.Width), (int)(30 + c.Item2 * image.Height)));
            Assert.Equal(expected, string.Concat(corners.Select(NameOf)));
            Assert.Equal('-', NameOf(page.GetPixel(20 + image.Width + 3, 40)));
        }
    }

    [Fact]
    public void Transparent_images_show_what_is_behind_them()
    {
        // One row: invisible, half opaque and fully opaque red.
        var image = RasterImage.Load(TestImages.BuildPng(3, 1, 6, [0, 255, 0, 0, 0, 255, 0, 0, 128, 255, 0, 0, 255]));
        using var page = Render(100, 100, p =>
        {
            p.FillDecoration(0, 0, 100, 100, new(0, 200, 0));
            p.DrawImage(null, image, 5, 5, 90, 90);
        });

        AssertClose(new(0, 200, 0), page.GetPixel(15, 50));
        AssertClose(new(128, 100, 0), page.GetPixel(50, 50));
        AssertClose(new(255, 0, 0), page.GetPixel(85, 50));

        static void AssertClose(SKColor expected, SKColor actual) => Assert.True(
            Math.Abs(expected.Red - actual.Red) <= 3 && Math.Abs(expected.Green - actual.Green) <= 3 && Math.Abs(expected.Blue - actual.Blue) <= 3,
            $"Expected {expected} but found {actual}.");
    }

    /// <summary>Rows are stored with filters that make them smaller, which the viewer has to undo.</summary>
    [Fact]
    public void Drawings_keep_every_pixel()
    {
        var random = new Random(1);
        const int size = 64;
        var rows = Enumerable.Range(0, size).SelectMany(y => Enumerable.Range(0, size).SelectMany(x =>
            y < 20 ? new byte[] { (byte)(4 * x), (byte)(4 * y), 100 } : y < 40 ? [(byte)random.Next(256), (byte)random.Next(256), 0] : [200, 200, (byte)(x % 7 * 30)]).Prepend((byte)0)).ToArray();
        var image = RasterImage.Load(TestImages.BuildPng(size, size, 2, rows));
        using var page = Render(size, size, p => p.DrawImage(null, image, 0, 0, size, size));

        for (var i = 0; i < size * size; i++)
        {
            var pixel = page.GetPixel(i % size, i / size);
            Assert.Equal(image.Pixels!.Colors.AsSpan(3 * i, 3), [pixel.Red, pixel.Green, pixel.Blue]);
        }
    }

    internal static byte[] FourColors()
    {
        using var bitmap = new SKBitmap(64, 32);
        for (var y = 0; y < 32; y++)
            for (var x = 0; x < 64; x++) bitmap.SetPixel(x, y, y < 16 ? x < 32 ? Red : Green : x < 32 ? Blue : Yellow);
        return bitmap.Encode(SKEncodedImageFormat.Jpeg, 100).ToArray();
    }

    private static char NameOf(SKColor color) => (color.Red > 200, color.Green > 200, color.Blue > 200) switch
    {
        (true, false, false) => 'R',
        (false, true, false) => 'G',
        (false, false, true) => 'B',
        (true, true, false) => 'Y',
        _ => '-',
    };

    private static SKBitmap Render(double width, double height, Action<PageCanvas> draw)
    {
        var pdf = new MemoryStream();
        var document = new DocumentWriter(pdf, SampleDocuments.Properties("Images", "en"));
        draw(document.BeginPage(width, height));
        document.Finish();
        return Conversion.ToImage(pdf.ToArray(), page: 0, options: new RenderOptions(Dpi: 72));
    }
}
