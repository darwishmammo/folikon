using System.Text;
using System.Xml.Linq;
using Folikon.Core.Tests;
using UglyToad.PdfPig.Tokens;
using static Folikon.Tests.DocumentTests;

namespace Folikon.Tests;

public class AttachmentTests
{
    private static readonly byte[] Xml = Encoding.UTF8.GetBytes("<invoice>Müller</invoice>");

    private static readonly MetadataSchema Schema = new("Factur-X PDFA Extension Schema", "urn:factur-x:pdfa:CrossIndustryDocument:invoice:1p0#", "fx",
        [new("DocumentType", "INVOICE", "Kind of document"), new("ConformanceLevel", "A & <B>", "Level of the data")]);

    /// <summary>Readers look in different places. If one is missing, some of them do not find the file.</summary>
    [Fact]
    public void An_attachment_is_connected_in_every_place_readers_look()
    {
        using var pdf = Create(doc => doc.Attach(new Attachment("factur-x.xml", Xml, "text/xml", "Invoice data") { Relationship = AttachmentRelationship.Alternative }).Paragraph("a"));

        var associated = Assert.IsType<IndirectReferenceToken>(Assert.Single(pdf.Get<ArrayToken>(pdf.Catalog, "AF").Data));
        var tree = pdf.Get<ArrayToken>(pdf.Catalog, "Names/EmbeddedFiles/Names").Data;
        Assert.Equal("factur-x.xml", Assert.IsType<StringToken>(tree[0]).Data);
        Assert.Equal(associated.Data, Assert.IsType<IndirectReferenceToken>(tree[1]).Data);

        Assert.Equal(("Filespec", "Alternative"), (pdf.Name(associated, "Type"), pdf.Name(associated, "AFRelationship")));
        Assert.Equal(("factur-x.xml", "factur-x.xml", "Invoice data"),
            (pdf.Get<StringToken>(associated, "F").Data, pdf.Get<StringToken>(associated, "UF").Data, pdf.Get<StringToken>(associated, "Desc").Data));
        var file = pdf.Get<StreamToken>(associated, "EF/F");
        var places = pdf.Get<DictionaryToken>(associated, "EF").Data;
        Assert.Equal(Assert.IsType<IndirectReferenceToken>(places["F"]).Data, Assert.IsType<IndirectReferenceToken>(places["UF"]).Data);
        Assert.Equal(("EmbeddedFile", "text/xml", Xml.Length), (pdf.Name(file, "Type"), pdf.Name(file, "Subtype"), pdf.Number(file, "Params/Size")));
        Assert.Equal("D:20261227120000+00'00'", pdf.Get<StringToken>(file, "Params/ModDate").Data);
        Assert.Equal(Xml, PdfInspector.Content(file));
    }

    [Theory, InlineData(AttachmentRelationship.Unspecified), InlineData(AttachmentRelationship.Source), InlineData(AttachmentRelationship.Data), InlineData(AttachmentRelationship.Supplement)]
    public void The_relationship_is_written_as_the_standard_names_it(AttachmentRelationship relationship)
    {
        using var pdf = Create(doc => doc.Attach(new Attachment("a.txt", Xml, "text/plain", "Text") { Relationship = relationship }).Paragraph("a"));
        Assert.Equal(relationship.ToString(), pdf.Name(pdf.Catalog, "AF/0/AFRelationship"));
    }

    [Fact]
    public void Attachments_are_sorted_by_name_in_the_tree()
    {
        using var pdf = Create(doc =>
        {
            foreach (var name in new[] { "ä.txt", "b.txt", "a.txt" }) doc.Attach(new Attachment(name, Encoding.UTF8.GetBytes(name), "text/plain", "Text"));
            doc.Paragraph("a");
        });

        Assert.Equal(["a.txt", "b.txt", "ä.txt"], pdf.Get<ArrayToken>(pdf.Catalog, "Names/EmbeddedFiles/Names").Data.OfType<IDataToken<string>>().Select(t => t.Data));
        Assert.True(pdf.Pdf.Advanced.TryGetEmbeddedFiles(out var files));
        Assert.Equal(["a.txt", "b.txt", "ä.txt"], files.Select(f => Encoding.UTF8.GetString(f.Memory.Span)).Order(StringComparer.Ordinal));
    }

    [Theory, InlineData(""), InlineData(" "), InlineData("a/b.xml"), InlineData("a\\b.xml"), InlineData("a\nb.xml"), InlineData("a:b.xml")]
    public void Refuses_names_that_do_not_work_as_files(string name) =>
        Assert.Contains($"'{name.Replace('\n', ' ')}'", Refused(doc => doc.Attach(new Attachment(name, Xml, "text/xml", "Data"))));

    [Fact]
    public void A_document_knows_what_is_attached()
    {
        using var pdf = Create(doc =>
        {
            Assert.False(doc.HasAttachment("a.xml"));
            doc.Attach(new Attachment("a.xml", Xml, "text/xml", "Data")).Paragraph("a");
            // Names that only differ in this way would be the same file on Windows.
            Assert.True(doc.HasAttachment("a.xml"));
            Assert.True(doc.HasAttachment("A.XML"));
            Assert.False(doc.HasAttachment("b.xml"));
            Assert.Throws<ArgumentNullException>(() => doc.HasAttachment(null!));
        });
    }

    [Fact]
    public void Refuses_what_would_confuse_readers()
    {
        Assert.Contains("'A.xml'", Refused(doc => doc.Attach(new Attachment("a.xml", Xml, "text/xml", "Data")).Attach(new Attachment("A.xml", Xml, "text/xml", "Data"))));
        Assert.Contains("'xml'", Refused(doc => doc.Attach(new Attachment("a.xml", Xml, "xml", "Data"))));
        Assert.Contains("description", Refused(doc => doc.Attach(new Attachment("a.xml", Xml, "text/xml", " "))));
    }

    /// <summary>PDF/A limits the length of names and texts. Without these errors, the file would only claim to conform.</summary>
    [Fact]
    public void Refuses_what_is_too_long_for_the_standard()
    {
        Assert.Contains("127", Refused(doc => doc.Attach(new Attachment("a.xml", Xml, "text/" + new string('x', 123), "Data"))));
        Assert.Contains("32,767", Refused(doc => doc.Attach(new Attachment("a.xml", Xml, "text/xml", new string('x', 32_768)))));
        Assert.Contains("32,767", Refused(doc => doc.Attach(new Attachment(new string('ü', 16_384), Xml, "text/xml", "Data"))));
        using var pdf = Create(doc => doc.Attach(new Attachment("a.xml", Xml, "text/" + new string('x', 122), new string('x', 32_767))).Paragraph("a"));
        Assert.Equal(1, pdf.Pdf.NumberOfPages);
    }

    [Fact]
    public void Later_changes_to_the_content_have_no_effect()
    {
        var content = Xml.ToArray();
        var document = Pdf.Create(doc => Start(doc).Attach(new Attachment("a.xml", content, "text/xml", "Data")).Paragraph("a"));
        var expected = document.ToArray();
        content[0] = 0;
        Assert.Equal(expected, document.ToArray());
    }

    [Fact]
    public void Extra_metadata_is_written_with_its_description()
    {
        using var pdf = Create(doc => doc.Metadata(Schema).Paragraph("a"));
        var xmp = XDocument.Parse(Encoding.UTF8.GetString(pdf.Get<StreamToken>(pdf.Catalog, "Metadata").Data.Span));
        XNamespace fx = Schema.NamespaceUri, rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#", extension = "http://www.aiim.org/pdfa/ns/extension/",
            schema = "http://www.aiim.org/pdfa/ns/schema#", property = "http://www.aiim.org/pdfa/ns/property#";

        var values = xmp.Descendants(fx + "DocumentType").Single().Parent!;
        Assert.Equal(rdf + "Description", values.Name);
        Assert.Equal(("INVOICE", "A & <B>"), (values.Element(fx + "DocumentType")!.Value, values.Element(fx + "ConformanceLevel")!.Value));
        Assert.Equal("fx", values.GetPrefixOfNamespace(fx));

        var schemas = xmp.Descendants(extension + "schemas").Single().Element(rdf + "Bag")!.Elements(rdf + "li").ToList();
        Assert.Equal(["pdfuaid", "fx"], schemas.Select(s => s.Element(schema + "prefix")!.Value));
        Assert.Equal((Schema.Name, Schema.NamespaceUri), (schemas[1].Element(schema + "schema")!.Value, schemas[1].Element(schema + "namespaceURI")!.Value));
        var properties = schemas[1].Descendants(property + "name").Select(n => n.Parent!).ToList();
        Assert.Equal([("DocumentType", "Text", "external", "Kind of document"), ("ConformanceLevel", "Text", "external", "Level of the data")],
            properties.Select(p => (p.Element(property + "name")!.Value, p.Element(property + "valueType")!.Value, p.Element(property + "category")!.Value, p.Element(property + "description")!.Value)));
    }

    [Fact]
    public void Refuses_metadata_that_would_collide_or_break_the_file()
    {
        Assert.All(["dc", "xmp", "pdf", "pdfaid", "pdfuaid", "rdf", "xml", "XML", "1a", "a b", ""], prefix => Assert.Contains($"'{prefix}'", Refused(doc => doc.Metadata(Schema with { Prefix = prefix }))));
        Assert.Contains("'fx'", Refused(doc => doc.Metadata(Schema).Metadata(Schema with { NamespaceUri = "urn:other#" })));
        Assert.Contains("urn:factur-x", Refused(doc => doc.Metadata(Schema).Metadata(Schema with { Prefix = "gx" })));
        Assert.Contains("'a b'", Refused(doc => doc.Metadata(Schema with { Properties = [new("a b", "x", "y")] })));
        Assert.Contains("U+0001", Refused(doc => doc.Metadata(Schema with { Properties = [new("a", "\u0001", "y")] })));
        Assert.Contains("'a'", Refused(doc => doc.Metadata(Schema with { Properties = [new("a", "1", "y"), new("a", "2", "y")] })));
        Assert.All(["", " ", "http://www.aiim.org/pdfa/ns/id/", "http://purl.org/dc/elements/1.1/", "http://www.w3.org/XML/1998/namespace", "http://www.w3.org/2000/xmlns/"],
            address => Assert.Contains($"'{address}'", Refused(doc => doc.Metadata(Schema with { NamespaceUri = address }))));
        Assert.Contains("properties", Refused(doc => doc.Metadata(Schema with { Properties = [] })));
    }

    private static string Refused(Action<DocumentBuilder> build) =>
        Assert.Throws<DocumentException>(() => Pdf.Create(doc => { Start(doc).Paragraph("a"); build(doc); }).ToArray()).Message;
}
