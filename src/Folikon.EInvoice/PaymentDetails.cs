using Folikon.EInvoice.Design;

namespace Folikon.EInvoice;

/// <summary>What the invoice says about paying. The page and the data both use this, so that they say the same.</summary>
/// <param name="Terms">The terms (BT-20).</param>
/// <param name="DueDate">The last day for paying (BT-9).</param>
/// <param name="Iban">The account (BT-84).</param>
/// <param name="Bic">Its bank (BT-86).</param>
/// <param name="AccountName">Whose account it is (BT-85).</param>
/// <param name="Reference">What to write into the transfer (BT-83).</param>
/// <param name="PaidOn">When it was paid. In France, this takes the place of the due date (BT-9).</param>
internal sealed record PaymentDetails(string? Terms, DateOnly? DueDate = null, string? Iban = null, string? Bic = null, string? AccountName = null, string? Reference = null, DateOnly? PaidOn = null)
{
    /// <summary>Discounts for paying early, which the terms describe in words. There are none if nothing has to be paid.</summary>
    public IReadOnlyList<EarlyPayment> EarlyPayments { get; private init; } = [];

    /// <summary>The direct debit (BG-19), or null if no money is collected in this way.</summary>
    public DirectDebit? DirectDebit { get; private init; }

    /// <summary>The card (BG-18) that is charged or, with <see cref="IsPaidByCard"/>, was charged already.</summary>
    public PaymentCard? Card { get; private init; }

    /// <summary>True if nothing is due any more, because everything was paid with <see cref="Card"/>.</summary>
    public bool IsPaidByCard { get; private init; }

    public static PaymentDetails Of(Invoice invoice, InvoiceTotals totals)
    {
        var payment = invoice.Payment ?? new Payment();
        // Nobody should be asked to pay by mistake.
        if (invoice.Kind == InvoiceKind.CreditNote || totals.Due <= 0)
        {
            var isPaidByCard = payment.Card is not null && invoice.Kind == InvoiceKind.Invoice && totals is { Due: 0, Prepaid: > 0 };
            return new(payment.Terms, PaidOn: invoice.France is { } france && france.IsPaid(invoice, totals) ? france.PaidOn : null) { Card = isPaidByCard ? payment.Card : null, IsPaidByCard = isPaidByCard };
        }
        return new(payment.Terms ?? Describe(invoice, payment, totals.Due), payment.DueDate, payment.Iban, payment.Bic, payment.AccountName,
            payment.Reference ?? (payment.Iban is null ? null : invoice.Number)) { EarlyPayments = payment.EarlyPayments, DirectDebit = payment.DirectDebit, Card = payment.Card };
    }

    /// <summary>The due date and the discounts for paying earlier in words, or null if there are none, or no texts in this language.</summary>
    private static string? Describe(Invoice invoice, Payment payment, decimal due)
    {
        if (Labels.Get(invoice.Culture) is not { } labels) return null;
        var formats = Formats.For(invoice.Culture);
        var sentences = new List<string>();
        var collected = payment.DirectDebit is not null ? labels.TermsDirectDebit : payment.Card is not null ? labels.TermsCard : null;
        if (payment.DueDate is { } date) sentences.Add(collected is null ? Labels.Fill(labels.TermsDue, formats.Date(date)) : Labels.Fill(collected, formats.Money(due, invoice.Currency), formats.Date(date)));
        foreach (var early in payment.EarlyPayments)
            sentences.Add(Labels.Fill(labels.TermsEarly, formats.Date(early.Until), formats.Percent(early.Discount), formats.Money(due * (1 - early.Discount), invoice.Currency)));
        return sentences.Count > 0 ? string.Join(' ', sentences) : null;
    }
}
