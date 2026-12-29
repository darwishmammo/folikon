using System.Xml.Linq;
using Folikon.Core.Tests;
using Folikon.Samples;
using UglyToad.PdfPig.Tokens;

namespace Folikon.EInvoice.Tests;

public class SupportingDocumentTests
{
    private static readonly XNamespace Ram = "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100";

    [Theory]
    [InlineData("a.pdf", "application/pdf"), InlineData("SCAN.PDF", "application/pdf"), InlineData("Übersicht März.png", "image/png"), InlineData("a.jpg", "image/jpeg"), InlineData("a.jpeg", "image/jpeg")]
    [InlineData("a.csv", "text/csv"), InlineData("a.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"), InlineData("a.ods", "application/vnd.oasis.opendocument.spreadsheet")]
    public void The_type_follows_from_the_name(string name, string type) => Assert.Equal(type, new SupportingDocument(name, [1]).MediaType);

    [Theory, InlineData("a.docx"), InlineData("a.xml"), InlineData("a"), InlineData(""), InlineData(".pdf"), InlineData("x/a.pdf"), InlineData("x\\a.pdf"), InlineData("a\n.pdf"), InlineData("a?.pdf")]
    public void Impossible_names_are_refused_at_once(string name) => Assert.Equal("fileName", Assert.Throws<ArgumentException>(() => new SupportingDocument(name, [1])).ParamName);

    [Fact]
    public void The_message_says_what_is_possible()
    {
        var message = Assert.Throws<ArgumentException>(() => new SupportingDocument("a.docx", [1])).Message;
        Assert.StartsWith("'a.docx' cannot be a supporting document. The standard allows PDF, PNG, JPEG, CSV, XLSX and ODS", message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_document_is_refused_at_once() => Assert.Equal("content", Assert.Throws<ArgumentException>(() => new SupportingDocument("a.pdf", [])).ParamName);

    [Fact]
    public void A_file_keeps_its_name()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.csv");
        File.WriteAllBytes(path, [1, 2]);
        try
        {
            var document = SupportingDocument.FromFile(path, " Stunden ");
            Assert.Equal((Path.GetFileName(path), "Stunden", "text/csv"), (document.FileName, document.Description, document.MediaType));
            Assert.Equal([1, 2], document.Content);
        }
        finally { File.Delete(path); }
    }

    /// <summary>The data can hold a line break, but the list of attachments in a PDF cannot. This must not show only when saving.</summary>
    [Fact]
    public void Every_description_can_be_saved()
    {
        string[] descriptions = ["Stunden im Dezember\nMontage", "a\tb\u007Fc\u0085d", new('a', 50_000), new string('a', 999) + "😀 b"];
        var invoice = EInvoiceSamples.German() with { SupportingDocuments = [.. descriptions.Select((d, i) => new SupportingDocument($"{i}.pdf", [1], d))] };
        Assert.Empty(invoice.Check());
        using var pdf = new PdfInspector(Pdf.Create(doc => doc.Title("a").Culture("de-DE").AttachInvoice(invoice).Paragraph("a")).ToArray());
        var files = pdf.Get<ArrayToken>(pdf.Catalog, "AF").Data.ToDictionary(f => pdf.Get<StringToken>(f, "UF").Data);
        Assert.Equal("Stunden im Dezember Montage", pdf.Get<StringToken>(files["0.pdf"], "Desc").Data);
        Assert.Equal("a b c d", pdf.Get<StringToken>(files["1.pdf"], "Desc").Data);
        // Nobody reads more in a list of files, and the archiving standard has a limit.
        Assert.Equal(new string('a', 999) + "…", ((HexToken)pdf.Get(files["2.pdf"], "Desc")).Data);
        Assert.Equal(new string('a', 999) + "…", ((HexToken)pdf.Get(files["3.pdf"], "Desc")).Data);
        // The ready-made design shows them with their line breaks.
        Assert.NotEmpty((invoice with { SupportingDocuments = [new("a.pdf", [1], descriptions[0]), new("b.pdf", [1], "a\tb")] }).ToPdf().ToArray());
    }

    /// <summary>No system can save a longer name.</summary>
    [Fact]
    public void Names_have_at_most_255_characters()
    {
        Assert.Equal(255, new SupportingDocument(new string('a', 251) + ".pdf", [1]).FileName.Length);
        Assert.Contains("255", Assert.Throws<ArgumentException>(() => new SupportingDocument(new string('a', 252) + ".pdf", [1])).Message);
    }

    [Fact]
    public void They_are_in_the_data_with_their_content()
    {
        byte[] content = [1, 2, 3];
        var good = EInvoiceSamples.German();
        var invoice = good with
        {
            References = good.References with { Contract = "V-1", Project = "P-1" },
            SupportingDocuments = [new("a.pdf", content, "Stunden"), new("b.png", [4])],
        };
        // Whoever uses the array again does not change the invoice.
        content[0] = 99;

        var agreement = XDocument.Load(new MemoryStream(invoice.ToXml())).Descendants(Ram + "ApplicableHeaderTradeAgreement").Single();

        Assert.Equal(["ContractReferencedDocument", "AdditionalReferencedDocument", "AdditionalReferencedDocument", "SpecifiedProcuringProject"], agreement.Elements().TakeLast(4).Select(e => e.Name.LocalName));
        var documents = agreement.Elements(Ram + "AdditionalReferencedDocument").Select(d => d.Elements().Select(e => $"{e.Name.LocalName}={e.Value}{string.Concat(e.Attributes().Select(a => $" {a.Name}={a.Value}"))}")).ToList();
        Assert.Equal(["IssuerAssignedID=a.pdf", "TypeCode=916", "Name=Stunden", "AttachmentBinaryObject=AQID mimeCode=application/pdf filename=a.pdf"], documents[0]);
        Assert.Equal(["IssuerAssignedID=b.png", "TypeCode=916", "AttachmentBinaryObject=BA== mimeCode=image/png filename=b.png"], documents[1]);
    }
}
