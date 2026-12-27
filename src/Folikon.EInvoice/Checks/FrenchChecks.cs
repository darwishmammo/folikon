namespace Folikon.EInvoice.Checks;

/// <summary>
/// Finds what is missing for an invoice between French companies. The codes are those of the French rules
/// (AFNOR XP Z12-012), as published for Factur-X.
/// </summary>
internal static class FrenchChecks
{
    private const string France = "FR";
    private const int MaxNumberLength = 35, SirenLength = 9, MaxPriceDecimals = 6, MaxQuantityDecimals = 4;

    private static readonly string[] Frameworks = ["B1", "S1", "M1", "B2", "S2", "M2", "S3", "B4", "S4", "M4", "S5", "S6", "B7", "S7", "B8", "S8", "M8", "B9", "S9", "M9"];

    /// <summary>All rates of French VAT, including those of Corsica, the overseas departments and older ones for corrections.</summary>
    private static readonly decimal[] Rates = [0, 0.009m, 0.0105m, 0.0175m, 0.021m, 0.055m, 0.07m, 0.085m, 0.092m, 0.096m, 0.1m, 0.13m, 0.196m, 0.2m, 0.206m];

    public static IEnumerable<InvoiceProblem> Run(Invoice invoice)
    {
        var (seller, buyer) = (invoice.Seller, invoice.Buyer);
        if (invoice.France is not { } france)
        {
            // Without VAT IDs, it is probably an invoice to a private person.
            if (seller is { Address.Country: France, VatId: not null } && buyer is { Address.Country: France, VatId: not null })
            {
                yield return new("FOL112", "Since September 2026, invoices between French companies need more details, and the platforms that deliver them refuse invoices without them. Set France, Seller.CompanyId and Buyer.CompanyId with CompanyId.Siren, and the electronic addresses of both. " +
                    "If this invoice is not delivered by a platform yet, you can ignore this.", IsWarning: true);
            }
            yield break;
        }

        foreach (var (where, number) in invoice.PrecedingInvoices.Select((p, i) => ($"PrecedingInvoices[{i}].Number", p.Number)).Prepend(("Number", invoice.Number)))
        {
            if (number.Length > MaxNumberLength) yield return new("BR-FR-01", $"{where} has {number.Length} characters. In France, the number of an invoice can have at most {MaxNumberLength}.");
            else if (number.Any(c => !char.IsAsciiLetterOrDigit(c) && !"+-_/".Contains(c)))
                yield return new("BR-FR-02", $"{where} is '{number}'. In France, the number of an invoice can only have letters without accents, digits, and the characters + - _ /.");
        }
        if (france.LatePaymentPenalties.Length == 0) yield return new("BR-FR-05", "France.LatePaymentPenalties is empty, but French law asks for it. Write for example \"Pénalités de retard : trois fois le taux d’intérêt légal.\"");
        if (france.RecoveryCosts.Length == 0) yield return new("BR-FR-05", "France.RecoveryCosts is empty, but French law asks for it. Leave the property out to get the usual text.");
        if (france.Framework is { } framework && !Frameworks.Contains(framework))
            yield return new("BR-FR-08", $"France.Framework is '{framework}'. Use one of {string.Join(", ", Frameworks)}, or leave it out.");
        if (seller.CompanyId is not { Scheme: CompanyId.SirenScheme } company || !IsSiren(company.Value))
            yield return new("BR-FR-10", "Seller.CompanyId is not a SIREN. Set it to the nine digits of the company, for example CompanyId.Siren(\"123 456 789\").");
        if (buyer.CompanyId is { Scheme: CompanyId.SirenScheme } other && !IsSiren(other.Value))
            yield return new("BR-FR-32", $"Buyer.CompanyId is '{other.Value}', but a SIREN has nine digits.");
        if (buyer.ElectronicAddress is null) yield return new("BR-FR-12", "The platform does not know where to send the invoice. Set Buyer.ElectronicAddress, for example ElectronicAddress.French(\"987654321\") with the SIREN of the buyer.");
        if (seller.ElectronicAddress is null) yield return new("BR-FR-13", "The platform does not know where to send answers. Set Seller.ElectronicAddress, for example ElectronicAddress.French(\"123456789\") with the SIREN of the seller.");

        var rates = invoice.Lines.Select(l => l.Vat).Concat(invoice.Discounts.Concat(invoice.Charges).Select(a => a.Vat).OfType<Vat>()).Select(v => v.Rate);
        foreach (var rate in rates.Distinct().Where(r => !Rates.Contains(r)))
            yield return new("BR-FR-16", $"{Formats.For("en-GB").Percent(rate)} is not a rate of French VAT. The usual ones are 20, 10, 5.5 and 2.1 %.");

        foreach (var (i, line) in invoice.Lines.Index())
        {
            if (HasMoreDecimals(line.UnitPrice, MaxPriceDecimals)) yield return new("BR-FR-DEC-03", $"Lines[{i}].UnitPrice has more than {MaxPriceDecimals} decimals, which France does not allow. Use PriceQuantity to give the price for 100 or 1,000.");
            if (HasMoreDecimals(line.Quantity, MaxQuantityDecimals) || HasMoreDecimals(line.PriceQuantity, MaxQuantityDecimals))
                yield return new("BR-FR-DEC-02", $"Lines[{i}].Quantity or PriceQuantity has more than {MaxQuantityDecimals} decimals, which France does not allow. Round it, or use a smaller unit.");
        }
    }

    private static bool IsSiren(string value) => value.Length == SirenLength && value.All(char.IsAsciiDigit);

    private static bool HasMoreDecimals(decimal value, int decimals) => decimal.Round(value, decimals) != value;
}
