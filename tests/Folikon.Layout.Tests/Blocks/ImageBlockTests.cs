using Folikon.Core.Images;
using Folikon.Core.Tests.Images;
using Folikon.Layout.Blocks;
using Folikon.Layout.Text;
using UglyToad.PdfPig.Tokens;

namespace Folikon.Layout.Tests.Blocks;

public class ImageBlockTests
{
    private static readonly RasterImage Image = RasterImage.Load(TestImages.BuildJpeg(400, 200));

    [Theory, InlineData(null, null, 1000, 1000, 300, 150), InlineData(null, null, 150, 1000, 150, 75), InlineData(null, null, 1000, 100, 200, 100),
        InlineData(80.0, null, 1000, 1000, 80, 40), InlineData(null, 80.0, 1000, 1000, 160, 80), InlineData(80.0, 20.0, 1000, 1000, 40, 20), InlineData(600.0, null, 1000, 1000, 600, 300)]
    public void Images_fit_the_page_and_keep_their_proportions(double? width, double? height, double pageWidth, double pageHeight, double expectedWidth, double expectedHeight)
    {
        using var pdf = LayoutTest.Draw(Block(width, height), pageWidth, pageHeight);

        var box = pdf.Get<ArrayToken>(pdf.Catalog, "StructTreeRoot/K/K/0/A/BBox").Data.Select(n => ((NumericToken)n).Double).ToList();
        Assert.Equal([0, pageHeight - expectedHeight, expectedWidth, pageHeight], box.Select(n => Math.Round(n, 3)));
    }

    [Fact]
    public void An_image_moves_to_the_next_page_instead_of_shrinking_there()
    {
        var context = LayoutTest.Context();
        Assert.Null(Block().Place(new(1000, 149, IsFresh: false), context).Part);
        Assert.Equal(150, Block().Place(new(1000, 150, IsFresh: false), context).Part!.Height);
    }

    [Theory, InlineData(500.0, null, 400, 1000, "500 × 250"), InlineData(500.0, null, 600, 200, "500 × 250")]
    public void A_given_size_that_can_never_fit_is_an_error(double? width, double? height, double pageWidth, double pageHeight, string size)
    {
        var message = Assert.Throws<DocumentException>(() => Block(width, height).Place(new(pageWidth, pageHeight, true), LayoutTest.Context())).Message;

        Assert.Contains("'photo.jpg'", message);
        Assert.Contains(size, message);
        Assert.Contains(FormattableString.Invariant($"{pageWidth} × {pageHeight}"), message);
    }

    [Fact]
    public void Images_are_aligned_and_described()
    {
        using var pdf = LayoutTest.Draw(Block(100, alignment: HorizontalAlignment.Right), 300, 300);
        Assert.Equal("A photo", pdf.Get<StringToken>(pdf.Catalog, "StructTreeRoot/K/K/0/Alt").Data);
        Assert.Equal(200, pdf.Number(pdf.Catalog, "StructTreeRoot/K/K/0/A/BBox/0"));

        using var decoration = LayoutTest.Draw(new ImageBlock(Image, null, "photo.jpg", null, null, HorizontalAlignment.Left), 300, 300);
        Assert.False(((DictionaryToken)decoration.Get(decoration.Catalog, "StructTreeRoot/K")).Data.ContainsKey("K"));
    }

    [Fact]
    public void Knows_the_widths_it_needs()
    {
        Assert.Equal(300, Block().MeasureWidth(LayoutTest.Context()).Full);
        // A photo can always be smaller. If it claimed much room, words next to it would be divided.
        Assert.InRange(Block().MeasureWidth(LayoutTest.Context()).Comfortable, 1, 40);
        Assert.Equal(new WidthNeeds(80, 80, 80), Block(80).MeasureWidth(LayoutTest.Context()));
    }

    private static ImageBlock Block(double? width = null, double? height = null, HorizontalAlignment alignment = HorizontalAlignment.Left) =>
        new(Image, "A photo", "photo.jpg", width, height, alignment);
}
