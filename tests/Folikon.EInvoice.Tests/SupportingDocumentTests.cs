using System.Xml.Linq;
using Folikon.Samples;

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
