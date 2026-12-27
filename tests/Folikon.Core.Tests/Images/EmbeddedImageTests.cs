using Folikon.Core.Documents;
using Folikon.Core.Images;
using Folikon.Tests.Shared;
using UglyToad.PdfPig.Tokens;

namespace Folikon.Core.Tests.Images;

public class EmbeddedImageTests
{
    private static readonly RasterImage Photo = RasterImage.Load(TestImages.BuildJpeg());

    [Fact]
    public void Stores_a_photo_without_loss()
    {
        using var pdf = Write((_, page) => page.DrawImage(null, Photo, 10, 10, 40, 20));
        var image = pdf.Get<StreamToken>(pdf.Catalog, "Pages/Kids/0/Resources/XObject/Im1");

        Assert.Equal(("Image", "DCTDecode", "DeviceRGB"), (pdf.Name(image, "Subtype"), pdf.Name(image, "Filter"), pdf.Name(image, "ColorSpace")));
        Assert.Equal((40, 20, 8), (pdf.Number(image, "Width"), pdf.Number(image, "Height"), pdf.Number(image, "BitsPerComponent")));
        Assert.Equal(Photo.Jpeg!.File.ToArray(), image.Data.ToArray());
        Assert.False(image.StreamDictionary.Data.ContainsKey("Interpolate"));
    }

    [Fact]
    public void The_same_image_is_stored_once()
    {
        var again = RasterImage.Load(TestImages.BuildJpeg());
        var profile = TestImages.ColorProfile();
        RasterImage Colored(byte red) => RasterImage.Load(TestImages.BuildPng(1, 1, 2, [0, red, 0, 0], ("iCCP", [.. "Name\0\0"u8, .. TestImages.Compress(profile)])));
        using var pdf = Write((document, page) =>
        {
            page.DrawImage(null, Photo, 10, 10, 40, 20);
            page.DrawImage(null, again, 60, 10, 40, 20);
            page = document.BeginPage(200, 100);
            page.DrawImage(null, Colored(1), 10, 10, 40, 20);
            page.DrawImage(null, Colored(2), 10, 10, 40, 20);
            page.DrawImage(null, Photo, 10, 10, 40, 20);
        });

        Assert.Equal(["Im1"], Images(0).Keys);
        Assert.Equal(["Im1", "Im2", "Im3"], Images(1).Keys.Order(StringComparer.Ordinal));
        Assert.Equal(Images(0)["Im1"], Images(1)["Im1"]);
        // Both small images also share their colour profile.
        var spaces = new[] { "Im2", "Im3" }.Select(n => pdf.Get<ArrayToken>(Images(1)[n], "ColorSpace").Data).ToList();
        Assert.All(spaces, s => Assert.Equal("ICCBased", ((NameToken)s[0]).Data));
        Assert.Equal(spaces[0][1], spaces[1][1]);
        Assert.Equal(profile, PdfInspector.Content((StreamToken)pdf.Resolve(spaces[0][1])));

        IReadOnlyDictionary<string, IToken> Images(int page) => pdf.Get<DictionaryToken>(pdf.Catalog, $"Pages/Kids/{page}/Resources/XObject").Data;
    }

    /// <summary>Screen readers and reflowing viewers use this place, and veraPDF does not check it.</summary>
    [Fact]
    public void A_figure_states_where_it_is()
    {
        using var pdf = Write((document, page) =>
        {
            var figure = document.Root.AddChild(StructureType.Figure);
            figure.Description = "A photo";
            page.DrawImage(figure, Photo, 10, 30, 80, 40);
        });
        var attributes = pdf.Get(pdf.Catalog, "StructTreeRoot/K/K/0/A");

        Assert.Equal(("Layout", "Block"), (pdf.Name(attributes, "O"), pdf.Name(attributes, "Placement")));
        // The page is 100 high, and PDF counts from the bottom.
        Assert.Equal([10, 30, 90, 70], pdf.Get<ArrayToken>(attributes, "BBox").Data.Select(n => ((NumericToken)n).Double));
        Assert.Contains("/Figure", PdfInspector.Text(pdf.Get<StreamToken>(pdf.Catalog, "Pages/Kids/0/Contents")));
    }

    [Fact]
    public void Refuses_misuse_without_leaving_a_trace()
    {
        var before = Bytes((_, _) => { });
        Assert.Equal(before, Bytes((document, page) =>
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => page.DrawImage(null, Photo, double.NaN, 0, 10, 10));
            Assert.Throws<ArgumentOutOfRangeException>(() => page.DrawImage(null, Photo, 0, 0, 0, 10));
            Assert.Throws<ArgumentException>(() => page.DrawImage(document.Root, Photo, 0, 0, 10, 10));
        }));
    }

    private static PdfInspector Write(Action<DocumentWriter, PageCanvas> draw) => new(Bytes(draw));

    private static byte[] Bytes(Action<DocumentWriter, PageCanvas> draw)
    {
        var stream = new MemoryStream();
        var document = new DocumentWriter(stream, SampleDocuments.Properties("Images", "en"));
        draw(document, document.BeginPage(200, 100));
        document.Finish();
        return stream.ToArray();
    }
}
