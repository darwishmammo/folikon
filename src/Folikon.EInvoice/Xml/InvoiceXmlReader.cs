using System.Text;
using System.Xml;

namespace Folikon.EInvoice.Xml;

/// <summary>How a profile of Factur-X is labelled in the PDF.</summary>
/// <param name="Id">What the XML calls it (BT-24).</param>
/// <param name="Level">What the metadata of the PDF call it.</param>
/// <param name="FileName">The name that the XML must have.</param>
/// <param name="Version">The version of the metadata or, for XRechnung, of the standard.</param>
/// <param name="IsComplete">False for profiles that do not contain everything the law asks for. Their data are not the invoice.</param>
internal sealed record InvoiceProfile(string Id, string Level, string FileName = "factur-x.xml", string Version = "1.0", bool IsComplete = true)
{
    public static InvoiceProfile En16931 { get; } = new(CiiWriter.Profile, "EN 16931");

    public static IReadOnlyList<InvoiceProfile> All { get; } =
    [
        new("urn:factur-x.eu:1p0:minimum", "MINIMUM", IsComplete: false),
        new("urn:factur-x.eu:1p0:basicwl", "BASIC WL", IsComplete: false),
        new("urn:cen.eu:en16931:2017#compliant#urn:factur-x.eu:1p0:basic", "BASIC"),
        En16931,
        new("urn:cen.eu:en16931:2017#conformant#urn:factur-x.eu:1p0:extended", "EXTENDED"),
        new("urn:cen.eu:en16931:2017#compliant#urn:xeinkauf.de:kosit:xrechnung_3.0", "XRECHNUNG", "xrechnung.xml", "3.0"),
    ];
}

/// <summary>Finds out what kind of invoice an XML file from another program is. Its content is not checked.</summary>
internal static class InvoiceXmlReader
{
    private const string Root = "CrossIndustryInvoice", ProfileElement = "GuidelineSpecifiedDocumentContextParameter", Ubl = "urn:oasis:names:specification:ubl:";

    /// <summary>The profile, and the country of the seller if it is given.</summary>
    public static (InvoiceProfile Profile, string? SellerCountry) Read(byte[] xml)
    {
        try
        {
            using var reader = Open(xml, DtdProcessing.Prohibit);
            reader.MoveToContent();
            if (reader.LocalName != Root)
            {
                throw Refuse(reader.NamespaceURI.StartsWith(Ubl, StringComparison.Ordinal)
                    ? "This XML is an invoice in the format UBL. Factur-X and ZUGFeRD can only contain invoices in the format CII. Export it in that format."
                    : $"This XML is not an invoice. Its first element is '{Shorten(reader.Name)}' instead of '{Root}'.");
            }

            string? profile = null, country = null;
            var path = new Stack<string>();
            // A text can be in several pieces, for example with a comment between them.
            var text = new StringBuilder();
            // Reads up to the end, so that a damaged file is noticed as well.
            while (reader.Read())
            {
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element when !reader.IsEmptyElement:
                        path.Push(reader.LocalName);
                        text.Clear();
                        break;
                    case XmlNodeType.Text or XmlNodeType.CDATA:
                        text.Append(reader.Value);
                        break;
                    case XmlNodeType.EndElement when path.Count > 0:
                        if (path.Take(2).SequenceEqual(["ID", ProfileElement])) profile ??= Given.Optional(text.ToString());
                        if (path.Take(3).SequenceEqual(["CountryID", "PostalTradeAddress", "SellerTradeParty"])) country ??= Given.Optional(text.ToString());
                        path.Pop();
                        text.Clear();
                        break;
                }
            }
            if (profile is null) throw Refuse($"This XML does not say which profile it has. The element {ProfileElement} is missing or empty.");
            return (InvoiceProfile.All.FirstOrDefault(p => p.Id.Equals(profile, StringComparison.OrdinalIgnoreCase))
                ?? throw Refuse($"This XML has the profile '{Shorten(profile)}', which Factur-X 1.10 does not know. These are possible:\n{string.Join('\n', InvoiceProfile.All.Select(p => p.Id))}"), country);
        }
        catch (XmlException e)
        {
            throw Refuse(HasDocumentType(xml)
                ? "This XML contains a document type declaration (<!DOCTYPE …>). Such files can read other files of the computer or fill its memory, and no invoice needs one. Remove it."
                : $"The XML cannot be read{(e.LineNumber > 0 ? $" in line {e.LineNumber}" : "")}: {Shorten(e.Message, 300)}");
        }

        static InvoiceException Refuse(string message) => new(new InvoiceProblem("FOL120", message));
    }

    /// <summary>Opens XML so that a prepared file can neither read other files of the server nor fill its memory.</summary>
    private static XmlReader Open(byte[] xml, DtdProcessing documentType) => XmlReader.Create(new MemoryStream(xml), new() { DtdProcessing = documentType, XmlResolver = null });

    /// <summary>True if the beginning of the file can only be read by ignoring its document type.</summary>
    private static bool HasDocumentType(byte[] xml)
    {
        return CanBegin(DtdProcessing.Ignore) && !CanBegin(DtdProcessing.Prohibit);

        bool CanBegin(DtdProcessing documentType)
        {
            try
            {
                using var reader = Open(xml, documentType);
                reader.MoveToContent();
                return true;
            }
            catch (XmlException) { return false; }
        }
    }

    /// <summary>Text from a file of somebody else, which can have any length.</summary>
    private static string Shorten(string text, int length = 100) => text.Length <= length ? text : $"{text.AsSpan(0, length)}…";
}
