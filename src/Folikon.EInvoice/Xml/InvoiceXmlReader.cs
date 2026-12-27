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
            // Without these settings, a prepared file could read other files of the server or fill its memory.
            using var reader = XmlReader.Create(new MemoryStream(xml), new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            reader.MoveToContent();
            if (reader.LocalName != Root)
            {
                throw Refuse(reader.NamespaceURI.StartsWith(Ubl, StringComparison.Ordinal)
                    ? "This XML is an invoice in the format UBL. Factur-X and ZUGFeRD can only contain invoices in the format CII. Export it in that format."
                    : $"This XML is not an invoice. Its first element is '{reader.Name}' instead of '{Root}'.");
            }

            string? profile = null, country = null;
            var path = new Stack<string>();
            // Reads up to the end, so that a damaged file is noticed as well.
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && !reader.IsEmptyElement) path.Push(reader.LocalName);
                else if (reader.NodeType == XmlNodeType.EndElement && path.Count > 0) path.Pop();
                else if (reader.NodeType == XmlNodeType.Text)
                {
                    if (path.Take(2).SequenceEqual(["ID", ProfileElement])) profile ??= reader.Value.Trim();
                    if (path.Take(3).SequenceEqual(["CountryID", "PostalTradeAddress", "SellerTradeParty"])) country ??= reader.Value.Trim();
                }
            }
            if (profile is null) throw Refuse($"This XML does not say which profile it has. The element {ProfileElement} is missing or empty.");
            return (InvoiceProfile.All.FirstOrDefault(p => p.Id.Equals(profile, StringComparison.OrdinalIgnoreCase))
                ?? throw Refuse($"This XML has the profile '{profile}', which Factur-X 1.10 does not know. These are possible:\n{string.Join('\n', InvoiceProfile.All.Select(p => p.Id))}"), country);
        }
        catch (XmlException e)
        {
            throw Refuse($"The XML cannot be read{(e.LineNumber > 0 ? $" in line {e.LineNumber}" : "")}: {e.Message}");
        }

        static InvoiceException Refuse(string message) => new(new InvoiceProblem("FOL120", message));
    }
}
