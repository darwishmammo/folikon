namespace Folikon.EInvoice;

/// <summary>What is sold, as the French tax office wants to know it.</summary>
public enum FrenchSale
{
    /// <summary>Goods.</summary>
    Goods,

    /// <summary>Services.</summary>
    Services,

    /// <summary>Goods and services that do not depend on each other.</summary>
    Mixed,
}

/// <summary>
/// What invoices between French companies need in addition since 1 September 2026. The platform that delivers them
/// refuses invoices without it.
/// </summary>
/// <remarks>Seller and buyer also need <see cref="Party.CompanyId"/> with the SIREN, and <see cref="Party.ElectronicAddress"/>.</remarks>
public sealed record FrenchDetails
{
    /// <summary>What is sold. Together with whether it was already paid, this gives the "cadre de facturation" (BT-23).</summary>
    public required FrenchSale Sale { get; init => field = Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(Sale), value, "This is not one of the kinds."); }

    /// <summary>The "cadre de facturation" for special cases, such as "B4" for the final invoice after a deposit. It replaces the usual code.</summary>
    public string? Framework { get; init => field = Given.OptionalCode(value); }

    /// <summary>
    /// The day on which the buyer paid, for an invoice that was already paid in full (see <see cref="Invoice.Prepaid"/>).
    /// It is needed then, and takes the place of the due date in the data (BT-9).
    /// </summary>
    public DateOnly? PaidOn { get; init; }

    /// <summary>Your penalties for late payment, such as "Pénalités de retard : trois fois le taux d’intérêt légal." (note PMD).</summary>
    public required string LatePaymentPenalties { get; init => field = Given.Text(value); }

    /// <summary>The fixed sum for the costs of recovery (note PMT). The law sets it to 40 €, which is what the text says unless you change it.</summary>
    public string RecoveryCosts { get; init => field = Given.Text(value); } = "Indemnité forfaitaire pour frais de recouvrement en cas de retard de paiement : 40 €.";

    /// <summary>Your terms for paying early (note AAB). Without a text, it follows from <see cref="Payment.EarlyPayments"/>, or says that there is no discount.</summary>
    public string? EarlyPayment { get; init => field = Given.Optional(value); }

    /// <summary>The code for the kind of transaction (BT-23).</summary>
    internal string CodeFor(Invoice invoice, InvoiceTotals totals)
    {
        var letter = Sale switch { FrenchSale.Goods => "B", FrenchSale.Services => "S", _ => "M" };
        return Framework ?? letter + (invoice.Kind == InvoiceKind.Invoice && totals.Prepaid != 0 && totals.Due == 0 ? "2" : "1");
    }

    /// <summary>True for the codes that mean "already paid".</summary>
    internal bool IsPaid(Invoice invoice, InvoiceTotals totals) => CodeFor(invoice, totals) is "B2" or "S2" or "M2";

    /// <summary>All notes of an invoice: those that were given, and the three that French law asks for unless one was given with the same subject.</summary>
    internal static IReadOnlyList<InvoiceNote> AllNotes(Invoice invoice, PaymentDetails payment)
    {
        if (invoice.France is not { } france) return invoice.Notes;
        // Own terms are not about the discounts: they are only allowed together if nothing has to be paid.
        var discount = invoice.Payment is { EarlyPayments.Count: > 0, Terms: null } ? payment.Terms : null;
        InvoiceNote[] legal = [new(france.LatePaymentPenalties, "PMD"), new(france.RecoveryCosts, "PMT"), new(france.EarlyPayment ?? discount ?? "Pas d’escompte pour paiement anticipé.", "AAB")];
        return [.. invoice.Notes, .. legal.Where(l => invoice.Notes.All(n => n.Subject != l.Subject))];
    }
}
