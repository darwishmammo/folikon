namespace Folikon.EInvoice;

/// <summary>
/// All amounts of an invoice, calculated by the rules of EN 16931. Use them for your own layout, so that the page
/// shows the same amounts as the data.
/// </summary>
public sealed record InvoiceTotals
{
    /// <summary>The standard allows no more, also for currencies that have three.</summary>
    private const int MaxDecimals = 2;

    private InvoiceTotals() { }

    /// <summary>The amounts of each line, in the order of <see cref="Invoice.Lines"/>.</summary>
    public required IReadOnlyList<LineAmounts> Lines { get; init => field = Given.List(value); }

    /// <summary>Discounts on the invoice, divided by VAT if necessary.</summary>
    public required IReadOnlyList<AdjustmentAmount> Discounts { get; init => field = Given.List(value); }

    /// <summary>Charges on the invoice, divided by VAT if necessary.</summary>
    public required IReadOnlyList<AdjustmentAmount> Charges { get; init => field = Given.List(value); }

    /// <summary>The sum of the lines (BT-106).</summary>
    public required decimal LineTotal { get; init; }

    /// <summary>The sum of the discounts (BT-107).</summary>
    public required decimal DiscountTotal { get; init; }

    /// <summary>The sum of the charges (BT-108).</summary>
    public required decimal ChargeTotal { get; init; }

    /// <summary>The amount without VAT (BT-109).</summary>
    public decimal Net => LineTotal - DiscountTotal + ChargeTotal;

    /// <summary>The VAT for each rate, the highest first (BG-23).</summary>
    public required IReadOnlyList<VatAmount> VatAmounts { get; init => field = Given.List(value); }

    /// <summary>The sum of the VAT (BT-110).</summary>
    public decimal Vat => VatAmounts.Sum(v => v.Amount);

    /// <summary>The amount with VAT (BT-112).</summary>
    public decimal Gross => Net + Vat;

    /// <summary>What was already paid (BT-113).</summary>
    public required decimal Prepaid { get; init; }

    /// <summary>What is still to be paid (BT-115).</summary>
    public decimal Due => Gross - Prepaid;

    internal static InvoiceTotals Of(Invoice invoice)
    {
        var decimals = Math.Min(MaxDecimals, Formats.For("en-GB").Decimals(invoice.Currency));
        // The rule for all amounts is BR-FX-03: half a cent goes away from zero.
        decimal Round(decimal amount) => Math.Round(amount, decimals, MidpointRounding.AwayFromZero);

        var lines = invoice.Lines.Select((line, index) =>
        {
            var amount = Round(line.UnitPrice * line.Quantity / line.PriceQuantity);
            AdjustmentAmount Of(Adjustment a) => new(a.Reason, a.Fraction, amount, Round(a.Amount ?? amount * a.Fraction!.Value), line.Vat);
            IReadOnlyList<AdjustmentAmount> discounts = [.. line.Discounts.Select(Of)], charges = [.. line.Charges.Select(Of)];
            return new LineAmounts(line, (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), amount, discounts, charges, amount - Sum(discounts) + Sum(charges));
        }).ToList();

        var bases = InOrder(lines.GroupBy(l => l.Line.Vat), g => g.Key).Select(g => (Vat: g.Key, Amount: g.Sum(l => l.Net))).ToList();
        var invoiceDiscounts = invoice.Discounts.SelectMany(a => Divide(a, "BR-32", "discount", nameof(Invoice.Discounts))).ToList();
        var invoiceCharges = invoice.Charges.SelectMany(a => Divide(a, "BR-37", "charge", nameof(Invoice.Charges))).ToList();

        var taxed = bases.Concat(invoiceDiscounts.Select(d => (d.Vat, Amount: -d.Amount))).Concat(invoiceCharges.Select(c => (c.Vat, c.Amount)));
        var vatAmounts = InOrder(taxed.GroupBy(t => t.Vat), g => g.Key).Select(g =>
        {
            var amount = g.Sum(t => t.Amount);
            return new VatAmount(g.Key, amount, Round(amount * g.Key.Rate));
        }).ToList();

        var totals = new InvoiceTotals
        {
            Lines = lines, Discounts = invoiceDiscounts, Charges = invoiceCharges, VatAmounts = vatAmounts,
            LineTotal = lines.Sum(l => l.Net), DiscountTotal = Sum(invoiceDiscounts), ChargeTotal = Sum(invoiceCharges), Prepaid = Round(invoice.Prepaid),
        };
        // If an amount is too large, it has to show here and not when somebody reads it.
        _ = totals.Due;
        return totals;

        // A discount or charge on the invoice needs a VAT rate, because it changes the amount that is taxed.
        IEnumerable<AdjustmentAmount> Divide(Adjustment a, string rule, string kind, string list)
        {
            if (a.Fraction is { } fraction)
                return bases.Where(b => a.Vat is null || b.Vat == a.Vat).Select(b => new AdjustmentAmount(a.Reason, fraction, b.Amount, Round(b.Amount * fraction), b.Vat));
            var vat = a.Vat ?? (bases.Count == 1 ? bases[0].Vat : throw new InvoiceException(new InvoiceProblem(rule,
                $"The {kind} \"{a.Reason}\" on the invoice does not say which VAT applies to it, and the lines have {bases.Count} different ones. Name it in {list}, for example Adjustment.Fixed(10, \"{a.Reason}\", Vat.Standard(0.19m)).")));
            return [new(a.Reason, null, bases.FirstOrDefault(b => b.Vat == vat).Amount, Round(a.Amount!.Value), vat)];
        }

        static decimal Sum(IEnumerable<AdjustmentAmount> amounts) => amounts.Sum(a => a.Amount);
        static IEnumerable<T> InOrder<T>(IEnumerable<T> groups, Func<T, Vat> vat) => groups.OrderByDescending(g => vat(g).Rate).ThenBy(g => vat(g).Category, StringComparer.Ordinal);
    }
}

/// <summary>The amounts of a line.</summary>
public sealed record LineAmounts
{
    internal LineAmounts(InvoiceLine line, string id, decimal basis, IReadOnlyList<AdjustmentAmount> discounts, IReadOnlyList<AdjustmentAmount> charges, decimal net) =>
        (Line, Id, Base, Discounts, Charges, Net) = (line, id, basis, discounts, charges, net);

    /// <summary>The line.</summary>
    public InvoiceLine Line { get; }

    /// <summary>Its number on the invoice, from 1 (BT-126).</summary>
    public string Id { get; }

    /// <summary>Quantity times price.</summary>
    public decimal Base { get; }

    /// <summary>Its discounts (BG-27).</summary>
    public IReadOnlyList<AdjustmentAmount> Discounts { get; }

    /// <summary>Its charges (BG-28).</summary>
    public IReadOnlyList<AdjustmentAmount> Charges { get; }

    /// <summary>The amount without VAT, after discounts and charges (BT-131).</summary>
    public decimal Net { get; }
}

/// <summary>The amount of a discount or charge.</summary>
public sealed record AdjustmentAmount
{
    internal AdjustmentAmount(string reason, decimal? fraction, decimal basis, decimal amount, Vat vat) => (Reason, Fraction, Base, Amount, Vat) = (reason, fraction, basis, amount, vat);

    /// <summary>What it is for.</summary>
    public string Reason { get; }

    /// <summary>The percentage as a fraction, or null if it is a fixed amount.</summary>
    public decimal? Fraction { get; }

    /// <summary>What the percentage refers to.</summary>
    public decimal Base { get; }

    /// <summary>The amount without VAT.</summary>
    public decimal Amount { get; }

    /// <summary>The VAT that applies to it.</summary>
    public Vat Vat { get; }
}

/// <summary>The VAT of everything with the same rate.</summary>
public sealed record VatAmount
{
    internal VatAmount(Vat vat, decimal basis, decimal amount) => (Vat, Base, Amount) = (vat, basis, amount);

    /// <summary>The rate, or why there is none.</summary>
    public Vat Vat { get; }

    /// <summary>The amount without VAT (BT-116).</summary>
    public decimal Base { get; }

    /// <summary>The VAT (BT-117).</summary>
    public decimal Amount { get; }
}
