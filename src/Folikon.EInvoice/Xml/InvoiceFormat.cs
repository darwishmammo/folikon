namespace Folikon.EInvoice.Xml;

/// <summary>What the data of an invoice are written for. Both are UN/CEFACT Cross Industry Invoice.</summary>
internal enum InvoiceFormat
{
    /// <summary>Factur-X / ZUGFeRD in the profile EN 16931, which is inside a PDF.</summary>
    FacturX,

    /// <summary>XRechnung 3.0, which is a file of its own.</summary>
    XRechnung,
}
