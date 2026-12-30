using Folikon.EInvoice.Checks;
using Folikon.EInvoice.Design;
using Folikon.EInvoice.Xml;

namespace Folikon.EInvoice;

/// <summary>What kind of document it is (BT-3).</summary>
public enum InvoiceKind
{
    /// <summary>The buyer has to pay (380).</summary>
    Invoice,

    /// <summary>
    /// The buyer gets money back (381). The amounts are positive, as on the invoice that is credited, and
    /// <see cref="Invoice.PrecedingInvoices"/> should name it.
    /// </summary>
    CreditNote,
}

/// <summary>
/// An invoice. The page and the data for the buyer's software are both made from this object, so they always agree.
/// It cannot be changed, only copied with changes: <c>invoice with { Number = "2026-118" }</c>.
/// </summary>
/// <remarks>The numbers in brackets, such as BT-1, are those of the European standard EN 16931.</remarks>
public sealed record Invoice
{
    /// <summary>What kind of document it is. Without it, it is an invoice (BT-3).</summary>
    public InvoiceKind Kind { get; init => field = Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(Kind), value, "This is not one of the kinds."); }

    /// <summary>The number, which must be different for each invoice (BT-1).</summary>
    public required string Number { get; init => field = Given.Text(value); }

    /// <summary>The date of the invoice (BT-2).</summary>
    public required DateOnly Date { get; init; }

    /// <summary>The language and country, such as "de-DE" or "fr-BE". It decides on texts and formats, not on taxes.</summary>
    public required string Culture { get; init => field = Given.Text(value); }

    /// <summary>The currency of all amounts, as a code from ISO 4217 (BT-5). Without it, it is the euro.</summary>
    public string Currency { get; init => field = Given.Code(value); } = "EUR";

    /// <summary>Who sends the invoice (BG-4).</summary>
    public required Seller Seller { get; init => field = Given.NotNull(value); }

    /// <summary>Who receives the invoice (BG-7).</summary>
    public required Buyer Buyer { get; init => field = Given.NotNull(value); }

    /// <summary>What was sold (BG-25).</summary>
    public required IReadOnlyList<InvoiceLine> Lines { get; init => field = Given.List(value); }

    /// <summary>When it was delivered (BT-72).</summary>
    public DateOnly? DeliveryDate { get; init; }

    /// <summary>The period that the invoice covers, for example for rent (BG-14).</summary>
    public Period? Period { get; init; }

    /// <summary>Where it was delivered, if that is not the buyer's address (BG-13).</summary>
    public DeliveryPlace? DeliveryPlace { get; init; }

    /// <summary>Discounts on the whole invoice (BG-20).</summary>
    public IReadOnlyList<Adjustment> Discounts { get; init => field = Given.List(value); } = [];

    /// <summary>Extra charges on the whole invoice, such as shipping (BG-21).</summary>
    public IReadOnlyList<Adjustment> Charges { get; init => field = Given.List(value); } = [];

    /// <summary>What the buyer has already paid, including VAT (BT-113).</summary>
    public decimal Prepaid { get; init; }

    /// <summary>When and how to pay.</summary>
    public Payment? Payment { get; init; }

    /// <summary>Numbers that help the buyer to find what the invoice is about.</summary>
    public References References { get; init => field = Given.NotNull(value); } = new();

    /// <summary>Invoices that this one corrects, credits or follows (BG-3).</summary>
    public IReadOnlyList<PrecedingInvoice> PrecedingInvoices { get; init => field = Given.List(value); } = [];

    /// <summary>Other texts for the buyer (BG-1).</summary>
    public IReadOnlyList<InvoiceNote> Notes { get; init => field = Given.List(value); } = [];

    /// <summary>Files that prove what the invoice says, such as timesheets (BG-24). They become part of the data.</summary>
    public IReadOnlyList<SupportingDocument> SupportingDocuments { get; init => field = Given.List(value); } = [];

    /// <summary>What an invoice between French companies needs in addition.</summary>
    public FrenchDetails? France { get; init; }

    /// <summary>Calculates all amounts.</summary>
    /// <exception cref="InvoiceException">A fixed discount or charge on the invoice does not say which VAT applies to it, although there are several.</exception>
    public InvoiceTotals GetTotals() => InvoiceTotals.Of(this);

    /// <summary>Writes the data for the buyer's software: UN/CEFACT Cross Industry Invoice in the EN 16931 profile of Factur-X 1.10.</summary>
    /// <returns>An XML file in UTF-8.</returns>
    /// <exception cref="InvoiceException">Something is missing or wrong. The message lists all of it.</exception>
    public byte[] ToXml()
    {
        Verify();
        return CiiWriter.Write(this);
    }

    /// <summary>
    /// Writes an XRechnung 3.0, the form in which German authorities want their invoices: one XML file without a page, with the
    /// supporting documents inside. <see cref="CheckXRechnung"/> also tells you what is allowed, but probably wrong.
    /// </summary>
    /// <returns>An XML file in UTF-8.</returns>
    /// <exception cref="InvoiceException">Something is missing or wrong. The message lists all of it.</exception>
    public byte[] ToXRechnung()
    {
        Verify(InvoiceFormat.XRechnung);
        return CiiWriter.Write(this, InvoiceFormat.XRechnung);
    }

    /// <summary>
    /// Saves an XRechnung 3.0, the form in which German authorities want their invoices. An existing file is replaced, but only if
    /// there is no error. <see cref="CheckXRechnung"/> also tells you what is allowed, but probably wrong.
    /// </summary>
    /// <param name="path">The file, such as "invoice.xml".</param>
    /// <exception cref="InvoiceException">Something is missing or wrong. The message lists all of it.</exception>
    public void SaveXRechnung(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var xml = ToXRechnung();
        SafeFile.Write(path, file => file.Write(xml));
    }

    /// <summary>
    /// Looks for everything that is missing or wrong in an XRechnung: what <see cref="Check"/> finds, and what German authorities
    /// ask for in addition. Writing the XRechnung does this as well, and stops if there are errors.
    /// </summary>
    /// <returns>The errors first, and then warnings, which do not stop the invoice.</returns>
    public IReadOnlyList<InvoiceProblem> CheckXRechnung() => InvoiceChecks.Run(this, InvoiceFormat.XRechnung);

    /// <summary>
    /// Looks for everything that is missing or wrong by the rules of EN 16931. Writing the invoice does this as well, and
    /// stops if there are errors. That an invoice passes does not mean that its taxes are right, or that a font has all of its
    /// characters, which only shows when a document is saved.
    /// </summary>
    /// <returns>The errors first, and then warnings, which do not stop the invoice.</returns>
    public IReadOnlyList<InvoiceProblem> Check() => InvoiceChecks.Run(this);

    /// <summary>Makes a document in the ready-made design, with the data inside. It is a Factur-X / ZUGFeRD invoice.</summary>
    /// <param name="design">Logo, colour and the like. Without it, the invoice shows the name of the seller in blue.</param>
    /// <exception cref="InvoiceException">Something is missing or wrong, or there are no texts in this language. The message lists all of it.</exception>
    public PdfDocument ToPdf(InvoiceDesign? design = null) => ModernDesign.Create(this, design ?? new());

    /// <summary>Saves a document in the ready-made design as a file. An existing file is replaced, but only if there is no error.</summary>
    /// <param name="path">The file.</param>
    /// <param name="design">Logo, colour and the like.</param>
    /// <exception cref="InvoiceException">Something is missing or wrong, or there are no texts in this language. The message lists all of it.</exception>
    public void SavePdf(string path, InvoiceDesign? design = null) => ToPdf(design).Save(path);

    /// <summary>Writes a document in the ready-made design to a stream, which stays open.</summary>
    /// <param name="stream">Where to write.</param>
    /// <param name="design">Logo, colour and the like.</param>
    /// <exception cref="InvoiceException">Something is missing or wrong, or there are no texts in this language. The message lists all of it.</exception>
    public void SavePdf(Stream stream, InvoiceDesign? design = null) => ToPdf(design).Save(stream);

    /// <inheritdoc cref="SavePdf(string, InvoiceDesign?)"/>
    /// <param name="path">The file.</param>
    /// <param name="design">Logo, colour and the like.</param>
    /// <param name="cancellationToken">Stops between two pages.</param>
    public Task SavePdfAsync(string path, InvoiceDesign? design = null, CancellationToken cancellationToken = default) => ToPdf(design).SaveAsync(path, cancellationToken);

    /// <inheritdoc cref="SavePdf(Stream, InvoiceDesign?)"/>
    /// <param name="stream">Where to write.</param>
    /// <param name="design">Logo, colour and the like.</param>
    /// <param name="cancellationToken">Stops between two pages.</param>
    public Task SavePdfAsync(Stream stream, InvoiceDesign? design = null, CancellationToken cancellationToken = default) => ToPdf(design).SaveAsync(stream, cancellationToken);

    /// <summary>Stops if there are errors, and returns the warnings.</summary>
    internal IReadOnlyList<InvoiceProblem> Verify(InvoiceFormat format = InvoiceFormat.FacturX)
    {
        var problems = InvoiceChecks.Run(this, format);
        return problems.Any(p => !p.IsWarning) ? throw new InvoiceException([.. problems.Where(p => !p.IsWarning)]) : problems;
    }
}
