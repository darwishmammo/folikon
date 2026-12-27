namespace Folikon.EInvoice;

/// <summary>
/// All amounts of an invoice, calculated by the rules of EN 16931. Use them for your own layout, so that the page
/// shows the same amounts as the data.
/// </summary>
/// <param name="Lines">The amounts of each line, in the order of <see cref="Invoice.Lines"/>.</param>
/// <param name="Discounts">Discounts on the invoice, divided by VAT if necessary.</param>
/// <param name="Charges">Charges on the invoice, divided by VAT if necessary.</param>
/// <param name="LineTotal">The sum of the lines (BT-106).</param>
/// <param name="DiscountTotal">The sum of the discounts (BT-107).</param>
/// <param name="ChargeTotal">The sum of the charges (BT-108).</param>
/// <param name="Net">The amount without VAT (BT-109).</param>
/// <param name="VatAmounts">The VAT for each rate, the highest first (BG-23).</param>
/// <param name="Vat">The sum of the VAT (BT-110).</param>
/// <param name="Gross">The amount with VAT (BT-112).</param>
/// <param name="Prepaid">What was already paid (BT-113).</param>
/// <param name="Due">What is still to be paid (BT-115).</param>
public sealed record InvoiceTotals(IReadOnlyList<LineAmounts> Lines, IReadOnlyList<AdjustmentAmount> Discounts, IReadOnlyList<AdjustmentAmount> Charges,
    decimal LineTotal, decimal DiscountTotal, decimal ChargeTotal, decimal Net, IReadOnlyList<VatAmount> VatAmounts, decimal Vat, decimal Gross, decimal Prepaid, decimal Due)
{
    /// <summary>The standard allows no more, also for currencies that have three.</summary>
    private const int MaxDecimals = 2;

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

        var (lineTotal, discountTotal, chargeTotal) = (lines.Sum(l => l.Net), Sum(invoiceDiscounts), Sum(invoiceCharges));
        var net = lineTotal - discountTotal + chargeTotal;
        var vat = vatAmounts.Sum(v => v.Amount);
        var prepaid = Round(invoice.Prepaid);
        return new(lines.AsReadOnly(), invoiceDiscounts.AsReadOnly(), invoiceCharges.AsReadOnly(), lineTotal, discountTotal, chargeTotal, net, vatAmounts.AsReadOnly(), vat, net + vat, prepaid, net + vat - prepaid);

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
/// <param name="Line">The line.</param>
/// <param name="Id">Its number on the invoice, from 1 (BT-126).</param>
/// <param name="Base">Quantity times price.</param>
/// <param name="Discounts">Its discounts (BG-27).</param>
/// <param name="Charges">Its charges (BG-28).</param>
/// <param name="Net">The amount without VAT, after discounts and charges (BT-131).</param>
public sealed record LineAmounts(InvoiceLine Line, string Id, decimal Base, IReadOnlyList<AdjustmentAmount> Discounts, IReadOnlyList<AdjustmentAmount> Charges, decimal Net);

/// <summary>The amount of a discount or charge.</summary>
/// <param name="Reason">What it is for.</param>
/// <param name="Fraction">The percentage as a fraction, or null if it is a fixed amount.</param>
/// <param name="Base">What the percentage refers to.</param>
/// <param name="Amount">The amount without VAT.</param>
/// <param name="Vat">The VAT that applies to it.</param>
public sealed record AdjustmentAmount(string Reason, decimal? Fraction, decimal Base, decimal Amount, Vat Vat);

/// <summary>The VAT of everything with the same rate.</summary>
/// <param name="Vat">The rate, or why there is none.</param>
/// <param name="Base">The amount without VAT (BT-116).</param>
/// <param name="Amount">The VAT (BT-117).</param>
public sealed record VatAmount(Vat Vat, decimal Base, decimal Amount);
