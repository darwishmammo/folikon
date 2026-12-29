namespace Folikon.EInvoice.Checks;

/// <summary>
/// Finds what is missing for an invoice between French companies. The codes are those of the French rules
/// (AFNOR XP Z12-012), as published for Factur-X.
/// </summary>
internal static class FrenchChecks
{
    private const string France = "FR";
    private const int MaxNumberLength = 35, MaxAddressLength = 125, SirenLength = 9, MaxPriceDecimals = 6, FirstYear = 2000, LastYear = 2099;

    /// <summary>The kinds of transactions that a note with the subject BAR can name.</summary>
    private static readonly string[] Treatments = ["B2B", "B2BINT", "B2C", "B2CINT", "OUTOFSCOPE", "ARCHIVEONLY"];

    private static readonly string[] Frameworks = ["B1", "S1", "M1", "B2", "S2", "M2", "S3", "B4", "S4", "M4", "S5", "S6", "B7", "S7", "B8", "S8", "M8", "B9", "S9", "M9"];

    /// <summary>All rates of French VAT, including those of Corsica, the overseas departments and older ones for corrections.</summary>
    private static readonly decimal[] Rates = [0, 0.009m, 0.0105m, 0.0175m, 0.021m, 0.055m, 0.07m, 0.085m, 0.092m, 0.096m, 0.1m, 0.13m, 0.196m, 0.2m, 0.206m];

    /// <param name="invoice">The invoice.</param>
    /// <param name="totals">Its amounts, or null if they cannot be calculated.</param>
    public static IEnumerable<InvoiceProblem> Run(Invoice invoice, InvoiceTotals? totals)
    {
        var (seller, buyer) = (invoice.Seller, invoice.Buyer);
        if (invoice.France is not { } france)
        {
            // Without VAT IDs, it is probably an invoice to a private person.
            if (seller is { Address.Country: France, VatId: not null } && buyer is { Address.Country: France, VatId: not null })
            {
                yield return new("FOL112", "Since September 2026, invoices between French companies need more details, and the platforms that deliver them refuse invoices without them. Set France, Seller.CompanyId and Buyer.CompanyId with CompanyId.Siren, and the electronic addresses of both. " +
                    "If this invoice is not delivered by a platform yet, you can ignore this.", isWarning: true);
            }
            yield break;
        }

        if (invoice.SupportingDocuments.Count > 0)
            yield return new("FOL123", "Folikon cannot put supporting documents into an invoice with French details yet. The French rules allow only fixed words as their description, and platforms refuse all others. Leave SupportingDocuments empty, and send the documents separately.");
        foreach (var (where, number) in invoice.PrecedingInvoices.Select((p, i) => ($"PrecedingInvoices[{i}].Number", p.Number)).Prepend(("Number", invoice.Number)))
        {
            if (number.Length > MaxNumberLength) yield return new("BR-FR-01", $"{where} has {number.Length} characters. In France, the number of an invoice can have at most {MaxNumberLength}.");
            else if (number.Any(c => !char.IsAsciiLetterOrDigit(c) && !"+-_/".Contains(c)))
                yield return new("BR-FR-02", $"{where} is '{number}'. In France, the number of an invoice can only have letters without accents, digits, and the characters + - _ /.");
        }
        foreach (var (where, date) in InvoiceChecks.DatesOf(invoice).Where(d => d.Date.Year is (< FirstYear or > LastYear) and >= 1900))
            yield return new("BR-FR-03", $"{where} has the year {date.Year}. The French rules allow only {FirstYear} to {LastYear}.");
        foreach (var subject in invoice.Notes.Select(n => n.Subject).Where(s => s is "PMD" or "PMT" or "AAB" or "TXD").GroupBy(s => s).Where(g => g.Count() > 1))
            yield return new("BR-FR-06", $"Several Notes have the subject {subject.Key}, but in France there can be only one. Put the texts into one note.");
        if (france.LatePaymentPenalties.Length == 0) yield return new("BR-FR-05", "France.LatePaymentPenalties is empty, but French law asks for it. Write for example \"Pénalités de retard : trois fois le taux d’intérêt légal.\"");
        if (france.RecoveryCosts.Length == 0) yield return new("BR-FR-05", "France.RecoveryCosts is empty, but French law asks for it. Leave the property out to get the usual text.");
        if (france.Framework is { } framework && !Frameworks.Contains(framework))
            yield return new("BR-FR-08", $"France.Framework is '{framework}'. Use one of {string.Join(", ", Frameworks)}, or leave it out.");
        if (seller.CompanyId is not { Scheme: CompanyId.SirenScheme } company || !IsSiren(company.Value))
            yield return new("BR-FR-10", "Seller.CompanyId is not a SIREN. Set it to the nine digits of the company, for example CompanyId.Siren(\"123 456 789\").");
        if (buyer.CompanyId is { Scheme: CompanyId.SirenScheme } other && !IsSiren(other.Value))
            yield return new("BR-FR-32", $"Buyer.CompanyId is '{other.Value}', but a SIREN has nine digits.");
        foreach (var (i, note) in invoice.Notes.Index().Where(n => n.Item.Subject == "BAR"))
        {
            if (!Treatments.Contains(note.Text)) yield return new("BR-FR-20", $"Notes[{i}] has the subject BAR and the text '{note.Text}'. Use one of {string.Join(", ", Treatments)}, or leave the note out.");
            else if (note.Text == "B2B" && buyer.CompanyId is not { Scheme: CompanyId.SirenScheme }) yield return new("BR-FR-11", $"Notes[{i}] says that the buyer is a French company. Set Buyer.CompanyId with CompanyId.Siren.");
            else if (note.Text == "B2B" && buyer.ElectronicAddress is { } sendTo && !(sendTo.Scheme == ElectronicAddress.FrenchScheme && sendTo.Value.StartsWith(buyer.CompanyId!.Value, StringComparison.Ordinal)))
                yield return new("BR-FR-21", $"Notes[{i}] says that the buyer is a French company, but Buyer.ElectronicAddress is not an address in the French directory that starts with its SIREN. Use ElectronicAddress.French.");
        }
        foreach (var (where, address) in new[] { ("Seller.ElectronicAddress", seller.ElectronicAddress), ("Buyer.ElectronicAddress", buyer.ElectronicAddress) })
        {
            if (address is null) continue;
            if (address.Value.Length > MaxAddressLength) yield return new("BR-FR-25", $"{where} has {address.Value.Length} characters, but only {MaxAddressLength} are allowed.");
            if (address.Scheme == ElectronicAddress.FrenchScheme && address.Value.Any(c => !char.IsAsciiLetterOrDigit(c) && !"+-_.".Contains(c)))
                yield return new("BR-FR-23", $"{where} is '{address.Value}'. An address in the French directory can only have letters without accents, digits, and the characters + - _ .");
        }
        if (buyer.ElectronicAddress is null) yield return new("BR-FR-12", "The platform does not know where to send the invoice. Set Buyer.ElectronicAddress, for example ElectronicAddress.French(\"987654321\") with the SIREN of the buyer.");
        if (seller.ElectronicAddress is null) yield return new("BR-FR-13", "The platform does not know where to send answers. Set Seller.ElectronicAddress, for example ElectronicAddress.French(\"123456789\") with the SIREN of the seller.");

        var rates = invoice.Lines.Select(l => l.Vat).Concat(invoice.Discounts.Concat(invoice.Charges).Select(a => a.Vat).OfType<Vat>()).Select(v => v.Rate);
        foreach (var rate in rates.Distinct().Where(r => !Rates.Contains(r)))
            yield return new("BR-FR-16", $"{Formats.For("en-GB").Percent(rate)} is not a rate of French VAT. The usual ones are 20, 10, 5.5 and 2.1 %.");

        if (invoice.Currency != "EUR")
            yield return new("BR-FR-CO-12", $"Currency is {invoice.Currency}. In other currencies than the euro, France also wants the VAT in euros, which Folikon cannot write yet. Write the invoice in euros.");
        if (invoice.Kind == InvoiceKind.CreditNote && invoice.PrecedingInvoices.All(p => p.Date is null))
            yield return new("BR-FR-CO-05", "In France, a credit note has to name the invoice that it belongs to, with its date. Set PrecedingInvoices, for example [new(\"2026-0300\", new(2026, 12, 1))].");
        if (totals is not null)
        {
            if (!france.IsPaid(invoice, totals))
            {
                if (france.PaidOn is not null) yield return new("BR-FR-CO-09", "France.PaidOn is only for invoices that were already paid in full. Set Prepaid to the whole amount, or leave PaidOn out.");
            }
            else if (totals.Due != 0 || totals.Prepaid != totals.Gross)
                yield return new("BR-FR-CO-09", $"France.Framework '{france.Framework}' means that the invoice was already paid in full, but Prepaid is not the whole amount. Correct one of them.");
            else if (france.PaidOn is null)
                yield return new("BR-FR-CO-09", "The invoice was already paid in full, and France wants to know when. Set France.PaidOn to the day of the payment.");
        }
        if (invoice.Kind == InvoiceKind.Invoice && totals is { Due: > 0 } && invoice.Payment?.DueDate < invoice.Date)
            yield return new("BR-FR-CO-07", "Payment.DueDate is before the date of the invoice, which France does not allow.");

        foreach (var (i, line) in invoice.Lines.Index())
        {
            // With more decimals than any country allows, there is an error already.
            if (InvoiceChecks.HasMoreDecimals(line.UnitPrice, MaxPriceDecimals) && !InvoiceChecks.HasMoreDecimals(line.UnitPrice, InvoiceChecks.MaxPriceDecimals)) yield return new("BR-FR-DEC-03", $"Lines[{i}].UnitPrice has more than {MaxPriceDecimals} decimals, which France does not allow. Use PriceQuantity to give the price for 100 or 1,000.");
        }
    }

    private static bool IsSiren(string value) => value.Length == SirenLength && value.All(char.IsAsciiDigit);
}
