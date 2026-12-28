using System.IO.Compression;
using System.Text;
using Folikon.Core.Tests;
using UglyToad.PdfPig.Tokens;

namespace Folikon.Tests;

public class SvgImageTests
{
    private const string Chart = "<svg viewBox='0 0 80.5 40' xmlns='http://www.w3.org/2000/svg'><rect width='40' height='40' fill='red' filter='url(#a)'/></svg>";

    [Fact]
    public void Images_are_recognised_by_their_content()
    {
        var folder = Directory.CreateTempSubdirectory("folikon").FullName;
        try
        {
            var zipped = new MemoryStream();
            using (var gzip = new GZipStream(zipped, CompressionLevel.Optimal, leaveOpen: true)) gzip.Write(Encoding.UTF8.GetBytes(Chart));
            File.WriteAllText(Path.Combine(folder, "chart.svg"), Chart);
            File.WriteAllBytes(Path.Combine(folder, "chart.svgz"), zipped.ToArray());
            // With a mark for the encoding, or in one where each letter has two bytes.
            File.WriteAllText(Path.Combine(folder, "marked.svg"), "\n" + Chart, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            File.WriteAllText(Path.Combine(folder, "utf16.svg"), Chart, Encoding.Unicode);
            Assert.All(Directory.GetFiles(folder), f => Assert.Equal((81, 40), ImageSource.FromFile(f) is var i ? (i.Width, i.Height) : default));
            Assert.Equal(81, ImageSource.FromStream(zipped is { Position: >= 0 } ? new MemoryStream(zipped.ToArray()) : zipped).Width);
        }
        finally { Directory.Delete(folder, recursive: true); }
        Assert.Contains("'logo.svg'", Assert.Throws<ImageException>(() => ImageSource.FromBytes("<svg/>"u8.ToArray(), "logo.svg")).Message);
    }

    [Fact]
    public void Missing_characters_follow_the_setting_of_the_document()
    {
        var image = ImageSource.FromBytes("<svg viewBox='0 0 80 40' xmlns='http://www.w3.org/2000/svg'><text y='20'>Süd ✓</text></svg>"u8.ToArray(), "chart.svg");
        static DocumentBuilder Start(DocumentBuilder doc) => doc.Title("SVG").Culture("en-GB").Created(new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero));

        var stream = new MemoryStream();
        var message = Assert.Throws<MissingCharacterException>(() => Pdf.Create(doc => Start(doc).Image(image, "a")).Save(stream)).Message;
        Assert.All(["'chart.svg'", "U+2713"], t => Assert.Contains(t, message));
        // The error comes before anything is written.
        Assert.Equal(0, stream.Length);

        var document = Pdf.Create(doc => Start(doc).ReplaceMissingCharacters().Image(image, "a"));
        using var pdf = new PdfInspector(document.ToArray());
        Assert.Contains("Süd ✓", pdf.Pdf.GetPage(1).Text);
        Assert.Equal("FOL001", Assert.Single(document.Warnings).Code);
    }

    [Fact]
    public void Text_has_the_font_of_the_document()
    {
        var image = ImageSource.FromBytes("<svg viewBox='0 0 80 40' xmlns='http://www.w3.org/2000/svg'><text y='20' font-family='Arial' font-weight='bold'>Total</text></svg>"u8.ToArray());
        // This family has no bold font. That is an error for text, but not for a chart.
        var font = FontFamily.FromFiles(Path.Combine(AppContext.BaseDirectory, "fonts", "SourceSans3-Regular.otf"));
        using var pdf = new PdfInspector(Pdf.Create(doc =>
        {
            doc.Title("SVG").Culture("en-GB").Theme(new Theme { Font = font });
            doc.Image(image, "a");
            doc.Image(image, "b");
        }).ToArray());
        Assert.All(pdf.Pdf.GetPage(1).Letters, l => Assert.Contains("SourceSans", l.FontName));
        Assert.Single(((DictionaryToken)pdf.Get(pdf.Catalog, "Pages/Kids/0/Resources/XObject")).Data);
    }

    [Fact]
    public void They_are_placed_like_other_images()
    {
        var image = ImageSource.FromBytes(Encoding.UTF8.GetBytes(Chart), "chart.svg");
        var document = Pdf.Create(doc =>
        {
            doc.Title("SVG").Culture("en-GB").Created(new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero)).Margins(20);
            doc.Image(image, "Half of it is red");
            doc.Image(image, "Again").Width(161);
            doc.DecorativeImage(image).Height(20).AlignRight();
        });
        using var pdf = new PdfInspector(document.ToArray());
        var figures = Tag.Read(pdf).OfType("Figure").ToList();
        Assert.Equal(["Half of it is red", "Again"], figures.Select(f => pdf.Get<StringToken>(f.Element, "Alt").Data));
        // Without a size, it is as large as on a screen: 80.5 pixels are 60.375 points.
        Assert.Equal([60.375, 161], figures.Select(f => pdf.Number(f.Element, "A/BBox/2") - pdf.Number(f.Element, "A/BBox/0")));
        Assert.Equal([30, 80], figures.Select(f => pdf.Number(f.Element, "A/BBox/3") - pdf.Number(f.Element, "A/BBox/1")));

        var warning = Assert.Single(document.Warnings);
        Assert.Equal("FOL010", warning.Code);
        Assert.All(["'chart.svg'", "'filter'"], t => Assert.Contains(t, warning.Message));
    }
}
