using Folikon.Core.Fonts;
using Folikon.Tests.Shared;
using PDFtoImage;
using SkiaSharp;

namespace Folikon.Conformance.Tests;

public class RenderingTests
{
    [Theory, InlineData("one-page"), InlineData("cff-font")]
    public void Renders_text_where_it_was_drawn(string sample)
    {
        var pdf = new MemoryStream();
        SampleDocuments.All[sample](pdf);
        var font = sample == "one-page" ? DefaultFonts.Bold : SampleDocuments.LoadSourceSans();
        var width = SampleDocuments.WidthOf(Assert.Single(SampleDocuments.Shape(font, SampleDocuments.Heading, "de")), SampleDocuments.HeadingSize);
        var capHeight = font.CapHeight * SampleDocuments.HeadingSize / font.UnitsPerEm;

        const int scale = 3;
        using var image = Conversion.ToImage(pdf.ToArray(), page: 0, options: new RenderOptions(Dpi: 72 * scale));

        // At this size one point is three pixels, so the edges of the heading can be checked closely.
        var heading = DarkArea(image, 0, 0, image.Width, (int)(108 * scale));
        Assert.InRange(heading.Left / (double)scale, SampleDocuments.Margin, SampleDocuments.Margin + 3);
        // The final 1 has more than three points of empty space on its right.
        Assert.InRange(heading.Right / (double)scale, SampleDocuments.Margin + width - 4, SampleDocuments.Margin + width + 1);
        Assert.InRange(heading.Top / (double)scale, SampleDocuments.HeadingBaseline - capHeight - 3, SampleDocuments.HeadingBaseline - capHeight + 1);
        // The g reaches below the baseline.
        Assert.InRange(heading.Bottom / (double)scale, SampleDocuments.HeadingBaseline + 2, SampleDocuments.HeadingBaseline + 7);

        var everything = DarkArea(image, 0, 0, image.Width, image.Height);
        Assert.InRange(everything.Left / (double)scale, SampleDocuments.Margin - 1, SampleDocuments.Margin + 3);
        Assert.InRange(everything.Right / (double)scale, SampleDocuments.PageWidth / 2, SampleDocuments.PageWidth - SampleDocuments.Margin + 1);
        Assert.InRange(everything.Bottom / (double)scale, 795, 805);
    }

    private static SKRectI DarkArea(SKBitmap image, int left, int top, int right, int bottom)
    {
        var area = new SKRectI(int.MaxValue, int.MaxValue, int.MinValue, int.MinValue);
        for (var y = top; y < bottom; y++)
        {
            for (var x = left; x < right; x++)
            {
                var pixel = image.GetPixel(x, y);
                if (pixel.Red > 160) continue;
                area = new(Math.Min(area.Left, x), Math.Min(area.Top, y), Math.Max(area.Right, x + 1), Math.Max(area.Bottom, y + 1));
            }
        }
        Assert.True(area.Left < area.Right, "Nothing was drawn.");
        return area;
    }
}
