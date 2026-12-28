using Folikon.Core.Documents;
using Folikon.Core.Fonts;
using Folikon.Tests.Shared;
using UglyToad.PdfPig.Tokens;

namespace Folikon.Core.Tests.Documents;

/// <summary>Some things on a page are only known when all pages are there, such as their number.</summary>
public class LaterDrawingTests
{
    [Fact]
    public void Decoration_can_be_drawn_after_later_pages()
    {
        var stream = new MemoryStream();
        var document = new DocumentWriter(stream, SampleDocuments.Properties("Later", "en"));
        var first = document.BeginPage(200, 100);
        first.DrawText(document.Root.AddChild(StructureType.Paragraph), 10, 20, 10, default, Text("Body"));
        var place = first.ReserveDecoration(DecorationKind.Footer);
        document.BeginPage(200, 100);
        document.BeginPage(200, 100);
        document.Flush();
        document.Draw(place, canvas =>
        {
            canvas.DrawDecorationText(10, 90, 8, default, Text("1 of 3"));
            canvas.FillDecoration(10, 92, 50, 1, new(255, 0, 0));
        });
        document.Finish();

        using var pdf = new PdfInspector(stream.ToArray());
        Assert.Equal("Body1 of 3", pdf.Pdf.GetPage(1).Text);
        var letter = pdf.Pdf.GetPage(1).Letters[4];
        Assert.Equal((10, 10), (Math.Round(letter.StartBaseLine.X, 3), Math.Round(letter.StartBaseLine.Y, 3)));
        Assert.Equal("Document(P[Body])", Tag.Read(pdf).ToString());
        // The whole piece is decoration, so nothing in it has to say so again.
        Assert.EndsWith("/Artifact<</Type/Pagination/Subtype/Footer>>BDC\n/L1 Do\nEMC\n", PdfInspector.Text(pdf.Get<StreamToken>(pdf.Catalog, "Pages/Kids/0/Contents")));
        var form = pdf.Get<StreamToken>(pdf.Catalog, "Pages/Kids/0/Resources/XObject/L1");
        Assert.Equal("Form", pdf.Name(form, "Subtype"));
        Assert.NotNull(pdf.Get<DictionaryToken>(form, "Resources/Font"));
        Assert.DoesNotContain("BDC", PdfInspector.Text(form));
    }

    [Fact]
    public void Each_place_is_drawn_exactly_once()
    {
        var document = new DocumentWriter(new MemoryStream(), SampleDocuments.Properties("Later", "en"));
        document.BeginPage(200, 100);
        var place = document.BeginPage(200, 100).ReserveDecoration(DecorationKind.Header);
        Assert.Contains("page 2", Assert.Throws<InvalidOperationException>(document.Finish).Message);
        document.Draw(place, _ => { });
        Assert.Contains("page 2", Assert.Throws<InvalidOperationException>(() => document.Draw(place, _ => { })).Message);
        document.Finish();
    }

    /// <summary>The page is already sent, so its structure cannot grow any more.</summary>
    [Fact]
    public void Only_decoration_can_come_later()
    {
        var document = new DocumentWriter(new MemoryStream(), SampleDocuments.Properties("Later", "en"));
        var place = document.BeginPage(200, 100).ReserveDecoration(DecorationKind.Header);
        var element = document.Root.AddChild(StructureType.Paragraph);
        Assert.Throws<InvalidOperationException>(() => document.Draw(place, c => c.DrawText(element, 10, 20, 10, default, Text("a"))));
    }

    private static Core.Text.ShapedRun Text(string text) => Assert.Single(SampleDocuments.Shape(DefaultFonts.Regular, text, "en"));
}
