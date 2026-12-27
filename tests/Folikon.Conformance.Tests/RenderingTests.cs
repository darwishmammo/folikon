using Folikon.Core.Documents;
using Folikon.Core.Fonts;
using Folikon.Core.Text;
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

    /// <summary>
    /// Some fonts draw é by naming e and an accent, which Folikon has to join. Each joined letter must look
    /// like its two parts drawn separately.
    /// </summary>
    [Fact]
    public void Letters_composed_of_two_others_look_the_same_as_their_parts()
    {
        const int accentX = 101, accentY = -20, columns = 12;
        const double size = 30, step = 45, unit = size / 1000;
        // Source Sans gives ƒ another name than the older fonts did, so no program can find it there.
        var parts = ComposedLetters.StandardEncoding.Keys.Where(c => c != 'ƒ').ToList();
        var targets = ComposedLetters.FreeTargets().Take(parts.Count).ToList();
        var composed = ComposedLetters.Load([.. parts.Zip(targets, (part, target) => (target, part, '´', accentX, accentY))]);
        var original = SampleDocuments.LoadSourceSans();

        using var actual = Render((page, i, x, y) => page.DrawDecorationText(x, y, size, default, Glyph(composed, targets[i])));
        using var expected = Render((page, i, x, y) =>
        {
            page.DrawDecorationText(x, y, size, default, Glyph(original, parts[i]));
            page.DrawDecorationText(x + accentX * unit, y - accentY * unit, size, default, Glyph(original, '´'));
        });

        for (var i = 0; i < parts.Count; i++)
        {
            var (missing, extra, dark) = (0, 0, 0);
            const int scale = 4;
            for (var y = (int)(step * scale * (i / columns)); y < (int)(step * scale * (i / columns + 1)); y++)
            {
                for (var x = (int)(step * scale * (i % columns)); x < (int)(step * scale * (i % columns + 1)); x++)
                {
                    if (IsDark(expected, x, y)) dark++;
                    // Edges may be off by a pixel, which is a 288th of an inch here.
                    if (IsDark(expected, x, y) && !IsNearDark(actual, x, y)) missing++;
                    if (IsDark(actual, x, y) && !IsNearDark(expected, x, y)) extra++;
                }
            }
            Assert.True(dark > 50 && missing == 0 && extra == 0, $"'{parts[i]}' with an accent: {dark} pixels, {missing} missing, {extra} extra.");
        }

        SKBitmap Render(Action<PageCanvas, int, double, double> draw)
        {
            var pdf = new MemoryStream();
            var document = new DocumentWriter(pdf, SampleDocuments.Properties("Letters", "en"));
            var page = document.BeginPage(columns * step, step * Math.Ceiling(parts.Count / (double)columns));
            for (var i = 0; i < parts.Count; i++) draw(page, i, 5 + step * (i % columns), step * (i / columns) + 33);
            document.Finish();
            return Conversion.ToImage(pdf.ToArray(), page: 0, options: new RenderOptions(Dpi: 288));
        }

        static ShapedRun Glyph(FontFace font, char character) =>
            new(font, character.ToString(), [new(font.GetGlyph(character), 0, font.GetAdvance(font.GetGlyph(character)), 0, 0)]);

        static bool IsDark(SKBitmap image, int x, int y) => image.GetPixel(x, y).Red < 128;

        static bool IsNearDark(SKBitmap image, int x, int y)
        {
            for (var i = 0; i < 9; i++)
                if (x + i % 3 - 1 is >= 0 and var nx && y + i / 3 - 1 is >= 0 and var ny && nx < image.Width && ny < image.Height && IsDark(image, nx, ny)) return true;
            return false;
        }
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
