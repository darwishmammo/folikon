using Folikon.EInvoice.Xml;

namespace Folikon.EInvoice;

/// <summary>Puts the data of an invoice into a document with your own layout.</summary>
public static class InvoiceDocumentExtensions
{
    private const string Germany = "DE";

    /// <summary>
    /// Attaches the data of an invoice, so that the document becomes a Factur-X / ZUGFeRD invoice. Folikon cannot check what
    /// your layout shows. By law, it has to show the same as the data; <see cref="Invoice.GetTotals"/> gives you the amounts.
    /// The supporting documents of the invoice are attached as well.
    /// </summary>
    /// <param name="doc">The document.</param>
    /// <param name="invoice">The invoice.</param>
    /// <param name="relationship">
    /// What the data are for the page. The usual value is right everywhere. In Germany no other is allowed; in France,
    /// <see cref="AttachmentRelationship.Data"/> and <see cref="AttachmentRelationship.Source"/> are possible as well.
    /// </param>
    /// <exception cref="InvoiceException">Something in the invoice is missing or wrong. The message lists all of it.</exception>
    public static DocumentBuilder AttachInvoice(this DocumentBuilder doc, Invoice invoice, AttachmentRelationship relationship = AttachmentRelationship.Alternative)
    {
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(invoice);
        foreach (var warning in invoice.Verify()) doc.Warn(warning.Code, warning.Message);
        Attach(doc, CiiWriter.Write(invoice), InvoiceProfile.En16931, relationship, invoice.Seller.Address.Country);
        // Software takes them from the data, which German rules demand. People can only open them here.
        foreach (var document in invoice.SupportingDocuments)
            doc.Attach(new Attachment(document.FileName, document.Content, document.MediaType, Describe(document)) { Relationship = AttachmentRelationship.Supplement });
        return doc;
    }

    /// <summary>The list of attachments in a PDF allows neither line breaks nor very long texts, which the data can have.</summary>
    private static string Describe(SupportingDocument document)
    {
        const int longest = 1000;
        var text = string.Concat((document.Description ?? "").Select(c => char.IsControl(c) ? ' ' : c));
        if (string.IsNullOrWhiteSpace(text)) return document.FileName;
        // Some characters, such as emoji, are pairs that must not be divided.
        return text.Length <= longest ? text : text[..(char.IsHighSurrogate(text[longest - 2]) ? longest - 2 : longest - 1)] + "…";
    }

    /// <summary>
    /// Attaches the data of an invoice that another program has written. They are only read as far as it is necessary to
    /// label them; whether they are right, and whether your layout shows the same, is not checked. Supporting documents stay inside
    /// the data. Attach them with <see cref="DocumentBuilder.Attach"/> as well if people should be able to open them.
    /// </summary>
    /// <param name="doc">The document.</param>
    /// <param name="xml">The data as UN/CEFACT Cross Industry Invoice, in one of the profiles of Factur-X or as XRechnung.</param>
    /// <param name="relationship">What the data are for the page. Without it, that follows from the profile.</param>
    /// <exception cref="InvoiceException">The XML is not an invoice in this format, or the relationship is not allowed for it.</exception>
    public static DocumentBuilder AttachInvoiceXml(this DocumentBuilder doc, byte[] xml, AttachmentRelationship? relationship = null)
    {
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(xml);
        var (profile, country) = InvoiceXmlReader.Read(xml);
        return Attach(doc, xml, profile, relationship ?? (profile.IsComplete ? AttachmentRelationship.Alternative : AttachmentRelationship.Data), country);
    }

    private static DocumentBuilder Attach(DocumentBuilder doc, byte[] xml, InvoiceProfile profile, AttachmentRelationship relationship, string? sellerCountry)
    {
        if (InvoiceProfile.All.Select(p => p.FileName).FirstOrDefault(doc.HasAttachment) is { } first)
            throw new DocumentException($"The document already contains an invoice ('{first}'), and no program would find a second one. Make a document for each invoice.");
        // The table in section 6.2.2 of Factur-X 1.10. Neither veraPDF nor Mustang checks this.
        AttachmentRelationship[] allowed = !profile.IsComplete ? [AttachmentRelationship.Data]
            : sellerCountry == Germany || profile.Level == "XRECHNUNG" ? [AttachmentRelationship.Alternative]
            : [AttachmentRelationship.Alternative, AttachmentRelationship.Source, AttachmentRelationship.Data];
        if (!allowed.Contains(relationship))
        {
            throw new InvoiceException(new InvoiceProblem("BR-HYBRID-11",
                $"The data cannot have the relationship '{relationship}' to the page. {(profile.IsComplete ? "For this seller" : $"For the profile {profile.Level}")}, only {string.Join(", ", allowed)} is allowed. Leave the relationship out to get the usual one."));
        }
        return doc
            .Attach(new Attachment(profile.FileName, xml, "text/xml", "Factur-X invoice data") { Relationship = relationship })
            .Metadata(new("Factur-X PDFA Extension Schema", "urn:factur-x:pdfa:CrossIndustryDocument:invoice:1p0#", "fx",
            [
                new("DocumentType", "INVOICE", "The type of the hybrid document"),
                new("DocumentFileName", profile.FileName, "The name of the embedded XML document"),
                new("Version", profile.Version, "The version of the standard applying to the embedded XML document"),
                new("ConformanceLevel", profile.Level, "The conformance level of the embedded XML document"),
            ]));
    }
}
