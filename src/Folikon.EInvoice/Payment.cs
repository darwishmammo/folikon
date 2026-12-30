namespace Folikon.EInvoice;

/// <summary>When and how the invoice is paid.</summary>
/// <remarks>
/// If nothing is due any more, and for credit notes, only <see cref="Terms"/> is used. Nobody should be asked to pay
/// by mistake, for example because a credit note was made as a copy of its invoice. The only exception is <see cref="Card"/>:
/// if <see cref="Invoice.Prepaid"/> is the whole amount, the invoice says that it was paid with this card.
/// </remarks>
public sealed record Payment
{
    /// <summary>The last day for paying (BT-9). With <see cref="DirectDebit"/> or <see cref="Card"/>, the day on which you collect the money.</summary>
    public DateOnly? DueDate { get; init; }

    /// <summary>Discounts for paying earlier, the earliest first. They become part of the payment terms (BT-20).</summary>
    public IReadOnlyList<EarlyPayment> EarlyPayments { get; init => field = Given.List(value); } = [];

    /// <summary>The payment terms in your own words (BT-20). Without them, Folikon describes the due date and discounts.</summary>
    public string? Terms { get; init => field = Given.Optional(value); }

    /// <summary>For collecting the money from the buyer's account. Then the buyer has nothing to transfer, so leave <see cref="Iban"/> out.</summary>
    public DirectDebit? DirectDebit { get; init; }

    /// <summary>For charging the buyer's card, now or before the invoice was written. Then the buyer has nothing to transfer, so leave <see cref="Iban"/> out.</summary>
    public PaymentCard? Card { get; init; }

    /// <summary>True if the seller collects the money, so that the buyer has nothing to transfer.</summary>
    internal bool IsCollected => DirectDebit is not null || Card is not null;

    /// <summary>The account to pay into (BT-84). Spaces do not matter.</summary>
    public string? Iban { get; init => field = Given.OptionalCode(value); }

    /// <summary>The bank of the account (BT-86).</summary>
    public string? Bic { get; init => field = Given.OptionalCode(value); }

    /// <summary>Whose account it is, if that is not clear from the seller's name (BT-85).</summary>
    public string? AccountName { get; init => field = Given.Optional(value); }

    /// <summary>
    /// What the buyer should write into the transfer (BT-83). Without it, that is the number of the invoice. If you collect the money
    /// with <see cref="DirectDebit"/> or <see cref="Card"/>, it is only on the invoice if you set it.
    /// </summary>
    public string? Reference { get; init => field = Given.Optional(value); }
}

/// <summary>A discount for paying early, in German "Skonto".</summary>
/// <param name="Until">The last day for the discount.</param>
/// <param name="Discount">The discount as a fraction: 0.02 for 2 %.</param>
public sealed record EarlyPayment(DateOnly Until, decimal Discount)
{
    /// <summary>The discount as a fraction: 0.02 for 2 %.</summary>
    public decimal Discount { get; init => field = Check(value); } = Check(Discount);

    private static decimal Check(decimal value) => value is > 0 and < 1
        ? value
        : throw new ArgumentOutOfRangeException(nameof(Discount), value, "The discount is a fraction between 0 and 1: write 0.02m for 2 %.");
}
