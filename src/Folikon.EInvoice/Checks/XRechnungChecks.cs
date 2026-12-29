namespace Folikon.EInvoice.Checks;

/// <summary>
/// Finds what an XRechnung needs in addition to the European standard. The codes are those of XRechnung 3.0.2 (BR-DE) and of
/// Peppol, from which XRechnung takes some rules.
/// </summary>
internal static class XRechnungChecks
{
    /// <summary>How much an amount can differ from its percentage because of rounding.</summary>
    private const decimal Tolerance = 0.02m;

    /// <param name="invoice">The invoice.</param>
    /// <param name="totals">Its amounts, or null if they cannot be calculated.</param>
    public static IEnumerable<InvoiceProblem> Run(Invoice invoice, InvoiceTotals? totals) =>
        [.. FindMissing(invoice), .. CheckTerms(invoice, isPaid: totals?.Due <= 0), .. CheckPeriods(invoice), .. totals is null ? [] : CheckPercentages(invoice, totals), .. CheckLimits(invoice)];

    private static IEnumerable<InvoiceProblem> FindMissing(Invoice invoice)
    {
        var (seller, buyer) = (invoice.Seller, invoice.Buyer);
        if (invoice.References.Buyer is null)
            yield return new("BR-DE-15", "The buyer's reference is missing, which tells the authority where the invoice belongs. Set References.Buyer to the number that the authority gave you, usually a \"Leitweg-ID\".");
        if (seller.ContactName is null) yield return new("BR-DE-5", "The seller has no contact, which every XRechnung needs. Set Seller.ContactName to a person or a department.");
        if (seller.Phone is null) yield return new("BR-DE-6", "The seller has no phone number, which every XRechnung needs. Set Seller.Phone.");
        if (seller.Email is null) yield return new("BR-DE-7", "The seller has no e-mail address, which every XRechnung needs. Set Seller.Email.");
        if (seller.ElectronicAddress is null)
            yield return new("PEPPOL-EN16931-R020", "The seller has no electronic address, to which answers are sent. Set Seller.ElectronicAddress, for example with ElectronicAddress.Email.");
        if (buyer.ElectronicAddress is null)
            yield return new("PEPPOL-EN16931-R010", "The buyer has no electronic address, to which the invoice is sent. Set Buyer.ElectronicAddress, for example with ElectronicAddress.LeitwegId or ElectronicAddress.Email.");

        foreach (var (where, address, city, postalCode) in new[] { ("Seller.Address", seller.Address, "BR-DE-3", "BR-DE-4"), ("Buyer.Address", buyer.Address, "BR-DE-8", "BR-DE-9"), ("DeliveryPlace.Address", invoice.DeliveryPlace?.Address, "BR-DE-10", "BR-DE-11") })
        {
            if (address is { City.Length: 0 }) yield return new(city, $"{where}.City is empty, but an XRechnung needs it. Set the city.");
            if (address is { PostalCode.Length: 0 }) yield return new(postalCode, $"{where}.PostalCode is empty, but an XRechnung needs it. Set the postal code.");
        }
    }

    private static IEnumerable<InvoiceProblem> CheckTerms(Invoice invoice, bool isPaid)
    {
        if (invoice.Payment is not { } payment) yield break;
        if (payment.Terms?.Split('\n').FirstOrDefault(l => l.Contains('#', StringComparison.Ordinal) && !Skonto.IsLine(l)) is { } wrong)
        {
            yield return new("BR-DE-18", $"Payment.Terms contains the line '{wrong}'. In an XRechnung, the sign # is only allowed in lines about discounts for paying early, such as #SKONTO#TAGE=14#PROZENT=2.00#. " +
                "Remove the sign. For such discounts, use Payment.EarlyPayments instead of Terms: Folikon then writes these lines itself.");
        }
        // Copies often still have them, but they are not written if nobody has to pay.
        if (isPaid || invoice.Kind == InvoiceKind.CreditNote) yield break;
        foreach (var (i, early) in payment.EarlyPayments.Index())
        {
            if (early.Until < invoice.Date) yield return new("BR-DE-18", $"Payment.EarlyPayments[{i}] ends before the date of the invoice. An XRechnung states the number of days from this date, which cannot be negative. Correct one of the dates.");
            if (InvoiceChecks.HasMoreDecimals(early.Discount * 100, 2)) yield return new("BR-DE-18", $"Payment.EarlyPayments[{i}] has a percentage with more than two decimals, which an XRechnung cannot state. Round it, for example to 0.0125m for 1.25 %.");
        }
    }

    /// <summary>Like the official rules, this only compares days that are given on both.</summary>
    private static IEnumerable<InvoiceProblem> CheckPeriods(Invoice invoice)
    {
        foreach (var (i, line) in invoice.Lines.Index())
        {
            if (line.Period?.From < invoice.Period?.From) yield return new("PEPPOL-EN16931-R110", $"Lines[{i}].Period begins before the Period of the invoice. Extend the one of the invoice, or leave it out.");
            if (line.Period?.To > invoice.Period?.To) yield return new("PEPPOL-EN16931-R111", $"Lines[{i}].Period ends after the Period of the invoice. Extend the one of the invoice, or leave it out.");
        }
    }

    /// <summary>In currencies without decimals, amounts are rounded so much that the official rules take them for a mistake.</summary>
    private static IEnumerable<InvoiceProblem> CheckPercentages(Invoice invoice, InvoiceTotals totals)
    {
        IEnumerable<(string Where, IReadOnlyList<Adjustment> Given, IReadOnlyList<AdjustmentAmount> Amounts)> all =
        [
            .. totals.Lines.Index().SelectMany(l => new[] { ($"Lines[{l.Index}].Discounts", l.Item.Line.Discounts, l.Item.Discounts), ($"Lines[{l.Index}].Charges", l.Item.Line.Charges, l.Item.Charges) }),
            ("Discounts", invoice.Discounts, totals.Discounts), ("Charges", invoice.Charges, totals.Charges),
        ];
        foreach (var (where, given, amounts) in all)
        {
            foreach (var (i, adjustment) in given.Index())
            {
                if (amounts.Any(a => a.Fraction is { } fraction && fraction == adjustment.Fraction && a.Reason == adjustment.Reason && Math.Abs(a.Amount - a.Base * fraction) > Tolerance))
                    yield return new("PEPPOL-EN16931-R040", $"{where}[{i}] (\"{adjustment.Reason}\") is a percentage, but {invoice.Currency} has no decimals, so the rounded amount differs too much from it for the rules of XRechnung. Give the amount with Adjustment.Fixed instead.");
            }
        }
    }

    private static IEnumerable<InvoiceProblem> CheckLimits(Invoice invoice)
    {
        if (invoice.France is not null)
            yield return new("FOL124", "France is set, but an XRechnung is for German rules and cannot hold these details. Leave France out: invoice with { France = null }.");
        if (invoice.PrecedingInvoices.Count > 1)
            yield return new("FOL125", "An XRechnung in the form that Folikon writes can name only one earlier invoice. Leave the most important one in PrecedingInvoices, and name the others in Notes.");
    }
}
