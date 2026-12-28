using System.Reflection;
using System.Text;
using System.Xml.Linq;
using Folikon.Core.Documents;
using Folikon.Core.Objects;

namespace Folikon.Core.Tests.Documents;

public class XmpMetadataTests
{
    private static readonly XNamespace Rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#", Dc = "http://purl.org/dc/elements/1.1/",
        Xmp = "http://ns.adobe.com/xap/1.0/", Pdf = "http://ns.adobe.com/pdf/1.3/", PdfaId = "http://www.aiim.org/pdfa/ns/id/",
        PdfuaId = "http://www.aiim.org/pdfua/ns/id/", Extension = "http://www.aiim.org/pdfa/ns/extension/",
        Schema = "http://www.aiim.org/pdfa/ns/schema#", Property = "http://www.aiim.org/pdfa/ns/property#";

    /// <summary>With the version of the assembly, but without the end of a preview, such as "-rc.1".</summary>
    private static readonly string Producer = "Folikon " + typeof(DocumentWriter).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('-')[0];

    private static readonly DocumentProperties Full = new()
    {
        Title = "Rechnung 2026-001",
        Language = "de-DE",
        Created = new DateTimeOffset(2026, 12, 27, 9, 5, 3, TimeSpan.FromHours(1)),
        Author = "Müller & Söhne",
        Subject = "Lieferung <Dezember>",
        Keywords = ["Rechnung", "Dezember"],
    };

    [Fact]
    public void States_the_standards_and_describes_the_document()
    {
        var xmp = Parse(Full);

        Assert.Equal(("3", "A", "1"), (Value(xmp, PdfaId + "part"), Value(xmp, PdfaId + "conformance"), Value(xmp, PdfuaId + "part")));
        Assert.Equal("x-default", xmp.Descendants(Dc + "title").Single().Descendants(Rdf + "li").Single().Attribute(XNamespace.Xml + "lang")!.Value);
        Assert.Equal(("Rechnung 2026-001", "de-DE", "Müller & Söhne", "Lieferung <Dezember>"),
            (Value(xmp, Dc + "title"), Value(xmp, Dc + "language"), Value(xmp, Dc + "creator"), Value(xmp, Dc + "description")));
        Assert.Equal(("2026-12-27T09:05:03+01:00", "2026-12-27T09:05:03+01:00"), (Value(xmp, Xmp + "CreateDate"), Value(xmp, Xmp + "ModifyDate")));
        Assert.Equal((Producer, "Rechnung, Dezember"), (Value(xmp, Pdf + "Producer"), Value(xmp, Pdf + "Keywords")));
    }

    [Fact]
    public void Declares_the_accessibility_marker_because_the_archiving_standard_does_not_know_it()
    {
        var schema = Parse(Full).Descendants(Extension + "schemas").Single();

        Assert.Equal(("http://www.aiim.org/pdfua/ns/id/", "pdfuaid"), (Value(schema, Schema + "namespaceURI"), Value(schema, Schema + "prefix")));
        Assert.Equal(("part", "Integer", "internal"), (Value(schema, Property + "name"), Value(schema, Property + "valueType"), Value(schema, Property + "category")));
        Assert.NotEmpty(Value(schema, Property + "description"));
    }

    /// <summary>PDF/A allows 32,767 bytes. Text beyond plain ASCII takes two bytes for each character.</summary>
    [Fact]
    public void Refuses_texts_that_are_too_long_for_the_file()
    {
        AssertTooLong("title", Full with { Title = new string('a', 32_768) });
        AssertTooLong("title", Full with { Title = new string('ä', 16_383) });
        AssertTooLong("author", Full with { Author = new string('a', 40_000) });
        AssertTooLong("subject", Full with { Subject = new string('a', 40_000) });
        AssertTooLong("keywords", Full with { Keywords = [.. Enumerable.Repeat(new string('a', 100), 400)] });
        (Full with { Title = new string('a', 32_767), Author = new string('ä', 16_382) }).Validate();

        static void AssertTooLong(string what, DocumentProperties properties)
        {
            var message = Assert.Throws<DocumentException>(properties.Validate).Message;
            Assert.Contains(what, message);
            Assert.Contains("32,767 bytes", message);
        }
    }

    [Fact]
    public void Repeats_the_same_values_in_the_older_information_dictionary()
    {
        var info = XmpMetadata.BuildInfo(Full);

        Assert.Equal(["Title", "Author", "Subject", "Keywords", "Producer", "CreationDate", "ModDate"], info.Keys);
        Assert.Equal(Write(PdfString.FromText("Rechnung 2026-001")), Write(info["Title"]));
        Assert.Equal(Write(PdfString.FromText("Müller & Söhne")), Write(info["Author"]));
        Assert.Equal("(Rechnung, Dezember)", Write(info["Keywords"]));
        Assert.Equal($"({Producer})", Write(info["Producer"]));
        Assert.Equal("(D:20261227090503+01'00')", Write(info["CreationDate"]));
        Assert.Equal("(D:20261227090503+01'00')", Write(info["ModDate"]));
    }

    [Fact]
    public void Leaves_out_what_was_not_given()
    {
        var minimal = new DocumentProperties { Title = "A", Language = "en", Created = new(2026, 1, 2, 3, 4, 5, TimeSpan.FromMinutes(-210)) };

        Assert.Equal(["Title", "Producer", "CreationDate", "ModDate"], XmpMetadata.BuildInfo(minimal).Keys);
        Assert.Equal("(D:20260102030405-03'30')", Write(XmpMetadata.BuildInfo(minimal)["CreationDate"]));
        var xmp = Parse(minimal);
        Assert.Equal("2026-01-02T03:04:05-03:30", Value(xmp, Xmp + "CreateDate"));
        Assert.Empty(xmp.Descendants(Dc + "creator").Concat(xmp.Descendants(Dc + "description")).Concat(xmp.Descendants(Pdf + "Keywords")));
    }

    [Fact]
    public void Titles_with_markup_and_emoji_survive()
    {
        const string title = "Müller & Söhne <AG> ]]> \"x\" 😀";

        Assert.Equal(title, Value(Parse(Full with { Title = title }), Dc + "title"));
    }

    [Theory, InlineData(null), InlineData(""), InlineData("  ")]
    public void Explains_how_to_set_a_missing_title_or_language(string? value)
    {
        Assert.Equal("The document has no title. Set one, for example doc.Title(\"Invoice 2026-001\").",
            Assert.Throws<DocumentException>((Full with { Title = value }).Validate).Message);
        Assert.Equal("The document has no language. Set one, for example doc.Culture(\"de-DE\").",
            Assert.Throws<DocumentException>((Full with { Language = value }).Validate).Message);
    }

    [Theory, InlineData("german"), InlineData("de_DE"), InlineData("de-"), InlineData("d"), InlineData("de DE")]
    public void Refuses_text_that_is_not_a_language_code(string language)
    {
        var error = Assert.Throws<DocumentException>((Full with { Language = language }).Validate);

        Assert.Contains($"'{language}'", error.Message);
        Assert.Contains("\"de-DE\"", error.Message);
    }

    [Theory, InlineData("de"), InlineData("de-DE"), InlineData("sr-Latn-RS"), InlineData("es-419"), InlineData("ca-valencia")]
    public void Accepts_language_codes(string language) => (Full with { Language = language }).Validate();

    [Fact]
    public void Names_characters_that_metadata_cannot_hold()
    {
        var error = Assert.Throws<DocumentException>((Full with { Title = "Abc\u0001" }).Validate);
        Assert.Contains("title", error.Message);
        Assert.Contains("U+0001", error.Message);
        Assert.Contains("position 3", error.Message);

        Assert.Contains("author", Assert.Throws<DocumentException>((Full with { Author = "a\nb" }).Validate).Message);
        Assert.Contains("subject", Assert.Throws<DocumentException>((Full with { Subject = "\uFFFF" }).Validate).Message);
        Assert.Contains("keywords", Assert.Throws<DocumentException>((Full with { Keywords = ["ok", "a" + "😀"[0]] }).Validate).Message);
    }

    private static XDocument Parse(DocumentProperties properties)
    {
        properties.Validate();
        var text = Encoding.UTF8.GetString(XmpMetadata.BuildXmp(properties));
        Assert.StartsWith("<?xpacket begin=\"\uFEFF\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?>", text, StringComparison.Ordinal);
        Assert.EndsWith("<?xpacket end=\"w\"?>", text, StringComparison.Ordinal);
        return XDocument.Parse(text);
    }

    private static string Value(XContainer container, XName name) => container.Descendants(name).Single().Value.Trim();

    private static string Write(PdfObject value)
    {
        var output = new PdfOutput();
        var stream = new MemoryStream();
        value.WriteTo(output);
        output.FlushTo(stream);
        return Encoding.Latin1.GetString(stream.ToArray());
    }
}
