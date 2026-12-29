using System.Text;
using System.Xml.Linq;
using Folikon.Core.Tests;
using Folikon.Samples;
using UglyToad.PdfPig.Tokens;

namespace Folikon.EInvoice.Tests;

public class AttachTests
{
    private const string Basic = "urn:cen.eu:en16931:2017#compliant#urn:factur-x.eu:1p0:basic", Extended = "urn:cen.eu:en16931:2017#conformant#urn:factur-x.eu:1p0:extended",
        XRechnung = "urn:cen.eu:en16931:2017#compliant#urn:xeinkauf.de:kosit:xrechnung_3.0";

    [Fact]
    public void The_data_is_in_the_document()
    {
        var invoice = EInvoiceSamples.German();
        using var pdf = Create(doc => doc.AttachInvoice(invoice));
        var file = pdf.Get<ArrayToken>(pdf.Catalog, "AF").Data.Single();
        Assert.Equal(("factur-x.xml", "text/xml"), (pdf.Get<StringToken>(file, "UF").Data, pdf.Name(file, "EF/F/Subtype")));
        Assert.Equal(invoice.ToXml(), PdfInspector.Content(pdf.Get<StreamToken>(file, "EF/F")));
        Assert.Equal(("INVOICE", "factur-x.xml", "1.0", "EN 16931"), Metadata(pdf));
    }

    /// <summary>They are in the data already, but people cannot open them there.</summary>
    [Fact]
    public void Supporting_documents_are_attached_as_well()
    {
        var invoice = EInvoiceSamples.German() with { SupportingDocuments = [new("Stunden März.pdf", [1, 2, 3], "Stundenzettel"), new("b.PNG", [4])] };
        using var pdf = Create(doc => doc.AttachInvoice(invoice));
        // PDF wants them in alphabetical order. Programs find the invoice by its name.
        var files = pdf.Get<ArrayToken>(pdf.Catalog, "AF").Data;
        Assert.Equal(
        [
            ("b.PNG", "image/png", "Supplement", "b.PNG"),
            ("factur-x.xml", "text/xml", "Alternative", "Factur-X invoice data"),
            ("Stunden März.pdf", "application/pdf", "Supplement", "Stundenzettel"),
        ], files.Select(f => (Text(f, "UF"), pdf.Name(f, "EF/F/Subtype"), pdf.Name(f, "AFRelationship"), Text(f, "Desc"))));
        Assert.Equal([1, 2, 3], PdfInspector.Content(pdf.Get<StreamToken>(files[2], "EF/F")));

        string Text(IToken file, string name) => pdf.Get(file, name) switch { HexToken hex => hex.Data, StringToken text => text.Data, var other => other.ToString()! };
    }

    /// <summary>No validator notices a wrong value here: neither veraPDF nor Mustang. For German invoices, it is wrong in law.</summary>
    [Fact]
    public void The_relationship_is_always_the_intended_one()
    {
        Assert.Equal("Alternative", Relationship(doc => doc.AttachInvoice(EInvoiceSamples.German())));
        Assert.Equal("Alternative", Relationship(doc => doc.AttachInvoice(EInvoiceSamples.French(3))));
        Assert.Equal("Data", Relationship(doc => doc.AttachInvoice(EInvoiceSamples.French(3), AttachmentRelationship.Data)));
        Assert.Equal("Source", Relationship(doc => doc.AttachInvoice(EInvoiceSamples.EnglishCreditNote(), AttachmentRelationship.Source)));

        var error = Assert.Throws<InvoiceException>(() => Relationship(doc => doc.AttachInvoice(EInvoiceSamples.German(), AttachmentRelationship.Data)));
        Assert.Equal("BR-HYBRID-11", Assert.Single(error.Problems).Code);
        Assert.Throws<InvoiceException>(() => Relationship(doc => doc.AttachInvoiceXml(EInvoiceSamples.German().ToXml(), AttachmentRelationship.Source)));
        // These say nothing that the specification knows for invoices.
        Assert.All([AttachmentRelationship.Supplement, AttachmentRelationship.Unspecified], r => Assert.Throws<InvoiceException>(() => Relationship(doc => doc.AttachInvoice(EInvoiceSamples.French(3), r))));
    }

    [Theory]
    [InlineData("urn:factur-x.eu:1p0:minimum", "MINIMUM", "factur-x.xml", "1.0", "Data")]
    [InlineData("urn:factur-x.eu:1p0:basicwl", "BASIC WL", "factur-x.xml", "1.0", "Data")]
    [InlineData(Basic, "BASIC", "factur-x.xml", "1.0", "Alternative")]
    [InlineData("urn:cen.eu:en16931:2017", "EN 16931", "factur-x.xml", "1.0", "Alternative")]
    [InlineData(Extended, "EXTENDED", "factur-x.xml", "1.0", "Alternative")]
    [InlineData(XRechnung, "XRECHNUNG", "xrechnung.xml", "3.0", "Alternative")]
    public void Foreign_xml_is_labelled_by_its_profile(string profile, string level, string fileName, string version, string relationship)
    {
        var xml = WithProfile(profile);
        using var pdf = Create(doc => doc.AttachInvoiceXml(xml));
        Assert.Equal(("INVOICE", fileName, version, level), Metadata(pdf));
        var file = pdf.Get<ArrayToken>(pdf.Catalog, "AF").Data.Single();
        Assert.Equal((fileName, relationship), (pdf.Get<StringToken>(file, "F").Data, pdf.Name(file, "AFRelationship")));
        Assert.Equal(xml, PdfInspector.Content(pdf.Get<StreamToken>(file, "EF/F")));
    }

    [Fact]
    public void Profiles_without_all_data_must_not_claim_to_be_the_invoice() =>
        Assert.Contains("MINIMUM", Assert.Throws<InvoiceException>(() => Create(doc => doc.AttachInvoiceXml(WithProfile("urn:factur-x.eu:1p0:minimum"), AttachmentRelationship.Alternative))).Message);

    [Fact]
    public void Refuses_what_is_not_an_invoice()
    {
        Assert.Contains("line 1", Refused("<rsm:CrossIndustryInvoice"));
        Assert.Contains("UBL", Refused("<Invoice xmlns=\"urn:oasis:names:specification:ubl:schema:xsd:Invoice-2\"/>"));
        Assert.Contains("UBL", Refused("<CreditNote xmlns=\"urn:oasis:names:specification:ubl:schema:xsd:CreditNote-2\"/>"));
        Assert.Contains("'order'", Refused("<order/>"));
        Assert.Contains("'urn:other'", Refused(Encoding.UTF8.GetString(WithProfile("urn:other"))));
        Assert.Contains("GuidelineSpecifiedDocumentContextParameter", Refused("<rsm:CrossIndustryInvoice xmlns:rsm=\"urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100\"/>"));
        // A document type can make a small file grow to gigabytes, or read files of the server.
        Refused("<!DOCTYPE a [<!ENTITY b SYSTEM \"file:///etc/passwd\">]><a>&b;</a>");
        Refused("");

        static string Refused(string xml) => Assert.Throws<InvoiceException>(() => Create(doc => doc.AttachInvoiceXml(Encoding.UTF8.GetBytes(xml)))).Message;
    }

    [Fact]
    public void Foreign_xml_gets_messages_that_help()
    {
        Assert.Contains("document type declaration", Refused("<!DOCTYPE a [<!ENTITY b SYSTEM \"file:///etc/passwd\">]><a>&b;</a>"));
        Assert.Contains("document type declaration", Refused("<?xml version=\"1.0\"?>\n<!DOCTYPE a><a/>"));
        Assert.DoesNotContain("document type declaration", Refused("<a><b></a>"));

        // Whatever is in the file, the message can be read and logged.
        Assert.InRange(Refused(Encoding.UTF8.GetString(WithProfile(new string('p', 5_000_000)))).Length, 100, 1000);
        Assert.InRange(Refused($"<{new string('r', 5_000_000)}/>").Length, 50, 1000);
        Assert.InRange(Refused($"<{new string('r', 100_000)}></b>").Length, 50, 1000);

        // Some programs write all texts like this.
        using var pdf = Create(doc => doc.AttachInvoiceXml(WithProfile($"<![CDATA[{Basic}]]>")));
        Assert.Equal("BASIC", Metadata(pdf).Level);
        using var divided = Create(doc => doc.AttachInvoiceXml(WithProfile($"{Basic[..20]}<!-- x --><![CDATA[{Basic[20..]}]]>")));
        Assert.Equal("BASIC", Metadata(divided).Level);

        static string Refused(string xml) => Assert.Throws<InvoiceException>(() => Create(doc => doc.AttachInvoiceXml(Encoding.UTF8.GetBytes(xml)))).Message;
    }

    [Fact]
    public void Only_one_invoice_per_document()
    {
        AssertRefused("factur-x.xml", doc => doc.AttachInvoice(EInvoiceSamples.German()).AttachInvoice(EInvoiceSamples.French(3)));
        AssertRefused("factur-x.xml", doc => doc.AttachInvoice(EInvoiceSamples.German()).AttachInvoiceXml(WithProfile(XRechnung)));
        AssertRefused("xrechnung.xml", doc => doc.AttachInvoiceXml(WithProfile(XRechnung)).AttachInvoice(EInvoiceSamples.German()));

        static void AssertRefused(string first, Action<DocumentBuilder> build)
        {
            var message = Assert.Throws<DocumentException>(() => Create(build)).Message;
            Assert.All(["already contains an invoice", first], part => Assert.Contains(part, message));
        }
    }

    [Fact]
    public void Problems_are_found_when_the_invoice_is_attached()
    {
        Assert.Contains("BR-02", Assert.Throws<InvoiceException>(() => Create(doc => doc.AttachInvoice(EInvoiceSamples.German() with { Number = "" }))).Message);

        var document = Pdf.Create(doc => Start(doc).AttachInvoice(EInvoiceSamples.German() with { DeliveryDate = null }));
        document.ToArray();
        Assert.Equal("FOL111", Assert.Single(document.Warnings).Code);
    }

    /// <summary>A web server creates many invoices at once, and may use the same object for several files.</summary>
    [Fact]
    public void An_invoice_can_be_saved_by_many_threads()
    {
        var invoice = EInvoiceSamples.French(50);
        var results = new byte[8][];
        Parallel.For(0, results.Length, i => results[i] = Pdf.Create(doc => Start(doc).AttachInvoice(invoice)).ToArray());
        Assert.All(results, r => Assert.Equal(results[0], r));
    }

    private static byte[] WithProfile(string profile) =>
        Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(EInvoiceSamples.French(3).ToXml()).Replace("<ram:ID>urn:cen.eu:en16931:2017</ram:ID>", $"<ram:ID>{profile}</ram:ID>", StringComparison.Ordinal));

    private static DocumentBuilder Start(DocumentBuilder doc)
    {
        doc.Title("Test").Culture("de-DE").Created(new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero)).Paragraph("Own layout");
        return doc;
    }

    private static PdfInspector Create(Action<DocumentBuilder> build) => new(Pdf.Create(doc => build(Start(doc))).ToArray());

    private static string Relationship(Action<DocumentBuilder> build)
    {
        using var pdf = Create(build);
        return pdf.Name(pdf.Catalog, "AF/0/AFRelationship");
    }

    private static (string Type, string File, string Version, string Level) Metadata(PdfInspector pdf)
    {
        XNamespace fx = "urn:factur-x:pdfa:CrossIndustryDocument:invoice:1p0#";
        var xmp = XDocument.Parse(Encoding.UTF8.GetString(pdf.Get<StreamToken>(pdf.Catalog, "Metadata").Data.Span));
        string Value(string name) => xmp.Descendants(fx + name).Single().Value;
        return (Value("DocumentType"), Value("DocumentFileName"), Value("Version"), Value("ConformanceLevel"));
    }
}
