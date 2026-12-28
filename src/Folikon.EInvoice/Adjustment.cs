namespace Folikon.EInvoice;

/// <summary>A discount or an extra charge. Which of them it is depends on the list that it is in.</summary>
public sealed record Adjustment
{
    private Adjustment(decimal? fraction, decimal? amount, string reason, Vat? vat) => (Fraction, Amount, Reason, Vat) = (fraction, amount, reason, vat);

    /// <summary>The percentage as a fraction, such as 0.1, or null if it is a fixed amount (BT-138, BT-94).</summary>
    public decimal? Fraction { get; }

    /// <summary>The fixed amount without VAT, or null if it is a percentage (BT-136, BT-92).</summary>
    public decimal? Amount { get; }

    /// <summary>What it is for, as it appears on the invoice (BT-139, BT-97).</summary>
    public string Reason { get; }

    /// <summary>The VAT that applies to it (BT-95), or null if it follows from the lines.</summary>
    public Vat? Vat { get; }

    /// <summary>A part of the amount that it belongs to.</summary>
    /// <param name="fraction">The part as a fraction: 0.1 for 10 %.</param>
    /// <param name="reason">What it is for, such as "Rabatt" or "Loyalty discount".</param>
    /// <param name="vat">
    /// Only for the invoice as a whole: the lines with this VAT. Without it, it applies to all lines and is divided by their VAT.
    /// </param>
    public static Adjustment Percent(decimal fraction, string reason, Vat? vat = null) => fraction is > 0 and <= 1
        ? new(fraction, null, Given.Text(reason, nameof(reason)), vat)
        : throw new ArgumentOutOfRangeException(nameof(fraction), fraction, "The percentage is a fraction above 0 and at most 1: write 0.1m for 10 %.");

    /// <summary>A fixed amount without VAT.</summary>
    /// <param name="amount">The amount, such as 12.50.</param>
    /// <param name="reason">What it is for, such as "Versand" or "Packaging".</param>
    /// <param name="vat">Only for the invoice as a whole: the VAT that applies to it. It can be left out if all lines have the same.</param>
    public static Adjustment Fixed(decimal amount, string reason, Vat? vat = null) => new(null, amount, Given.Text(reason, nameof(reason)), vat);
}
