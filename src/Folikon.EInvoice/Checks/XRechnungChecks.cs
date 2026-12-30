using System.Globalization;
using System.Text.RegularExpressions;

namespace Folikon.EInvoice.Checks;

/// <summary>
/// Finds what an XRechnung needs in addition to the European standard. The codes are those of XRechnung 3.0.2 (BR-DE) and of
/// Peppol, from which XRechnung takes some rules.
/// </summary>
internal static partial class XRechnungChecks
{
    /// <summary>How much an amount can differ from its percentage because of rounding.</summary>
    private const decimal Tolerance = 0.02m;

    /// <summary>The federal portal for invoices takes files of up to 15 MB, with everything in them.</summary>
    private const long LargestFile = 15_000_000;

    /// <summary>How many documents the same portal takes.</summary>
    private const int MostDocuments = 200;

    /// <summary>About how many characters a line of the invoice needs in the file.</summary>
    private const long LineSize = 1400;

    /// <param name="invoice">The invoice.</param>
    /// <param name="totals">Its amounts, or null if they cannot be calculated.</param>
    public static IEnumerable<InvoiceProblem> Run(Invoice invoice, InvoiceTotals? totals) =>
        [.. FindMissing(invoice), .. CheckDebitedAccount(invoice, isPaid: totals?.Due <= 0), .. CheckTerms(invoice, isPaid: totals?.Due <= 0), .. CheckPeriods(invoice), .. totals is null ? [] : CheckPercentages(invoice, totals), .. CheckLimits(invoice), .. LookForWarnings(invoice, totals)];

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

    /// <summary>If nothing is collected, as with a copy that became a credit note, the direct debit is not written.</summary>
    private static IEnumerable<InvoiceProblem> CheckDebitedAccount(Invoice invoice, bool isPaid)
    {
        if (!isPaid && invoice is { Kind: InvoiceKind.Invoice, Payment.DirectDebit: { Iban: null } })
            yield return new("BR-DE-31", "An XRechnung has to name the account from which you collect the money. Set Payment.DirectDebit.Iban to the buyer's IBAN.");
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

    private static IEnumerable<InvoiceProblem> LookForWarnings(Invoice invoice, InvoiceTotals? totals)
    {
        if (invoice.Seller.Phone is { } phone && phone.Count(char.IsAsciiDigit) < 3) yield return Warning("BR-DE-27", $"Seller.Phone is '{phone}', which has fewer than three digits, so it cannot be a phone number.");
        if (invoice.Seller.Email is { } email && !MailAddress().IsMatch(email)) yield return Warning("BR-DE-28", $"Seller.Email is '{email}', which does not look like an e-mail address.");

        const string mistake = "but its last two digits do not fit, so it probably has a typing mistake, and the invoice would not reach the authority. Compare it with the number that you were given.",
            wrongForm = "but does not have its form: 2 to 12 digits for the place, a part that the authority chooses, and two check digits, joined by hyphens, such as 04011000-1234512345-06. Compare it with the number that you were given. For an e-mail address, use ElectronicAddress.Email.";
        if (invoice.References.Buyer is { } reference && LeitwegId.LooksLikeOne(reference) && !LeitwegId.IsValid(reference))
            yield return Warning("FOL126", $"References.Buyer is '{reference}'. It looks like a Leitweg-ID, {mistake}");
        if (invoice.Buyer.ElectronicAddress is { Scheme: ElectronicAddress.LeitwegScheme, Value: { Length: > 0 } address } && !LeitwegId.IsValid(address))
            yield return Warning("FOL126", $"Buyer.ElectronicAddress is '{address}'. It is given as a Leitweg-ID, {(LeitwegId.HasForm(address) ? mistake : wrongForm)}");

        if (invoice.Kind == InvoiceKind.Invoice && totals?.Due > 0 && invoice.Payment is not { Iban: not null } and not { Terms: not null } and not { IsCollected: true })
            yield return Warning("FOL127", "The invoice does not say to which account the buyer should pay. Set Payment.Iban, or describe the way of paying in Payment.Terms.");

        const string ask = "or ask the authority how to send them.";
        // Four characters of the file stand for three bytes of a document.
        var size = invoice.SupportingDocuments.Sum(d => (d.Content.LongLength + 2) / 3 * 4) + invoice.Lines.Count * LineSize;
        if (size > LargestFile)
            yield return Warning("FOL128", string.Create(CultureInfo.InvariantCulture, $"The file will have about {Math.Ceiling(size / 1e5) / 10:0.0} MB, but the invoice portal of the German federation takes at most 15 MB. Make the supporting documents smaller, for example by scanning in black and white, {ask}"));
        if (invoice.SupportingDocuments.Count > MostDocuments)
            yield return Warning("FOL128", $"The invoice has {invoice.SupportingDocuments.Count} supporting documents, but the invoice portal of the German federation takes at most {MostDocuments}. Put several into one PDF, {ask}");

        foreach (var (where, code) in FindUnknownCodes(invoice))
            yield return Warning("FOL129", $"{where} uses the code '{code}'. The European standard allows it, but the validator that German authorities use does not know it yet (as of 31 August 2026), so they will probably refuse the invoice. Use another code if one fits, or ask the authority.");

        static InvoiceProblem Warning(string code, string message) => new(code, message, isWarning: true);
    }

    private static IEnumerable<(string Where, string Code)> FindUnknownCodes(Invoice invoice)
    {
        if (UnknownCodes.Currencies.Contains(invoice.Currency)) yield return ("Currency", invoice.Currency);
        foreach (var (name, party) in new (string, Party)[] { ("Seller", invoice.Seller), ("Buyer", invoice.Buyer) })
        {
            if (UnknownCodes.Countries.Contains(party.Address.Country)) yield return ($"{name}.Address.Country", party.Address.Country);
            if (party.VatId is { Length: > 2 } vatId && UnknownCodes.Countries.Contains(vatId[..2])) yield return ($"{name}.VatId", vatId[..2]);
            if (party.CompanyId?.Scheme is { } company && UnknownCodes.CompanySchemes.Contains(company)) yield return ($"{name}.CompanyId", company);
            if (party.ElectronicAddress?.Scheme is { } address && UnknownCodes.AddressSchemes.Contains(address)) yield return ($"{name}.ElectronicAddress", address);
        }
        if (invoice.DeliveryPlace is { } place && UnknownCodes.Countries.Contains(place.Address.Country)) yield return ("DeliveryPlace.Address.Country", place.Address.Country);
        foreach (var code in invoice.Lines.Select(l => l.Vat).Concat(invoice.Discounts.Concat(invoice.Charges).Select(a => a.Vat)).Select(v => v?.ReasonCode).OfType<string>().Distinct().Where(UnknownCodes.Exemptions.Contains))
            yield return ("Vat.Exempt or Vat.OutsideScope", code);
    }

    /// <summary>The pattern of the official rule. It is not a complete check.</summary>
    [GeneratedRegex(@"^[^@\s]+@([^@.\s]+\.)+[^@.\s]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex MailAddress();
}
