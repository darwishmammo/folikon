namespace Folikon.EInvoice;

/// <summary>A line of an invoice: something that was sold.</summary>
public sealed record InvoiceLine
{
    /// <summary>Describes a line.</summary>
    /// <param name="name">What was sold (BT-153).</param>
    /// <param name="quantity">How much of it (BT-129). A negative quantity takes something back.</param>
    /// <param name="unit">What the quantity counts (BT-130).</param>
    /// <param name="unitPrice">The price of one without VAT (BT-146). Discounts are given separately.</param>
    /// <param name="vat">How it is taxed (BT-151).</param>
    public InvoiceLine(string name, decimal quantity, Unit unit, decimal unitPrice, Vat vat) =>
        (Name, Quantity, Unit, UnitPrice, Vat) = (name, quantity, unit, unitPrice, vat);

    /// <summary>What was sold (BT-153).</summary>
    public string Name { get; init => field = Given.Text(value); }

    /// <summary>How much of it (BT-129).</summary>
    public decimal Quantity { get; init; }

    /// <summary>What the quantity counts (BT-130).</summary>
    public Unit Unit { get; init => field = Given.NotNull(value); }

    /// <summary>The price without VAT (BT-146).</summary>
    public decimal UnitPrice { get; init; }

    /// <summary>For how many the price is, such as 100 for screws (BT-149). Without it, the price is for one.</summary>
    public decimal PriceQuantity
    {
        get;
        init => field = value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(PriceQuantity), value, "The quantity that a price is for must be above 0, such as 100 for a price per hundred.");
    } = 1;

    /// <summary>How it is taxed (BT-151).</summary>
    public Vat Vat { get; init => field = Given.NotNull(value); }

    /// <summary>More about what was sold (BT-154).</summary>
    public string? Description { get; init => field = Given.Optional(value); }

    /// <summary>A remark (BT-127).</summary>
    public string? Note { get; init => field = Given.Optional(value); }

    /// <summary>The seller's number for the article (BT-155).</summary>
    public string? ArticleNumber { get; init => field = Given.Optional(value); }

    /// <summary>The buyer's number for the article (BT-156).</summary>
    public string? BuyerArticleNumber { get; init => field = Given.Optional(value); }

    /// <summary>The Global Trade Item Number, which is also the bar code (BT-157).</summary>
    public string? Gtin { get; init => field = Given.OptionalCode(value); }

    /// <summary>The number of the line in the buyer's order (BT-132).</summary>
    public string? OrderLine { get; init => field = Given.Optional(value); }

    /// <summary>When it was delivered or used, if that differs from the rest of the invoice (BG-26).</summary>
    public Period? Period { get; init; }

    /// <summary>Discounts on this line (BG-27). A percentage refers to quantity times price.</summary>
    public IReadOnlyList<Adjustment> Discounts { get; init => field = Given.List(value); } = [];

    /// <summary>Extra charges on this line (BG-28). A percentage refers to quantity times price.</summary>
    public IReadOnlyList<Adjustment> Charges { get; init => field = Given.List(value); } = [];
}
