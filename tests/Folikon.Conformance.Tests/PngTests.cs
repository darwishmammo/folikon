using System.Runtime.InteropServices;
using Folikon.Core.Images;
using SkiaSharp;

namespace Folikon.Conformance.Tests;

public class PngTests
{
    /// <summary>The suite covers every combination of colours, bits, filters, transparency and interlacing.</summary>
    [Fact]
    public void Decodes_every_image_of_the_png_suite_like_Skia()
    {
        var files = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "images"), "*.png").Where(f => !Path.GetFileName(f).StartsWith('x')).ToList();
        Assert.Equal(162, files.Count);
        var differences = files.Select(Compare).Where(d => d is not null).ToList();
        Assert.True(differences.Count == 0, string.Join("\n", differences));
    }

    private static string? Compare(string file)
    {
        var name = Path.GetFileName(file);
        var image = RasterImage.Load(File.ReadAllBytes(file));
        using var codec = SKCodec.Create(file);
        // Without a colour space, Skia returns the stored values.
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul, null);
        var expected = new byte[info.BytesSize];
        var pin = GCHandle.Alloc(expected, GCHandleType.Pinned);
        try { Assert.Equal(SKCodecResult.Success, codec.GetPixels(info, pin.AddrOfPinnedObject())); }
        finally { pin.Free(); }
        if ((image.Width, image.Height) != (info.Width, info.Height)) return $"{name}: {image.Width} x {image.Height} instead of {info.Width} x {info.Height}";

        var (channels, colors, alpha) = image.Pixels!;
        for (var i = 0; i < info.Width * info.Height; i++)
        {
            var actualAlpha = alpha?[i] ?? 255;
            if (Math.Abs(actualAlpha - expected[4 * i + 3]) > 1) return $"{name}: pixel {i} has opacity {actualAlpha} instead of {expected[4 * i + 3]}";
            for (var c = 0; c < 3 && actualAlpha > 0; c++)
            {
                var actual = colors[channels * i + (channels == 3 ? c : 0)];
                if (Math.Abs(actual - expected[4 * i + c]) > 1) return $"{name}: pixel {i} has channel {c} = {actual} instead of {expected[4 * i + c]}";
            }
        }
        return null;
    }
}
