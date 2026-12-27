using static Folikon.EInvoice.Tests.ModelTests;

namespace Folikon.EInvoice.Tests;

public class TotalsTests
{
    private static readonly Vat Full = Vat.Standard(0.19m), Reduced = Vat.Standard(0.07m);

    private static InvoiceLine Line(decimal quantity, decimal price, Vat vat) => new("Item", quantity, Unit.Piece, price, vat);

    private static InvoiceTotals Totals(params InvoiceLine[] lines) => (Example with { Lines = lines }).GetTotals();

    [Fact]
    public void The_sample_adds_up()
    {
        var totals = Totals(Line(2, 189.00m, Full) with { Discounts = [Adjustment.Percent(0.10m, "Rabatt")] }, Line(12, 12.90m, Full), Line(50, 0.85m, Full),
            Line(1, 34.90m, Reduced), Line(3, 89.50m, Full), Line(4.5m, 58.00m, Full), Line(1, 45.00m, Full));

        Assert.Equal([340.20m, 154.80m, 42.50m, 34.90m, 268.50m, 261.00m, 45.00m], totals.Lines.Select(l => l.Net));
        Assert.Equal(["1", "2", "3", "4", "5", "6", "7"], totals.Lines.Select(l => l.Id));
        Assert.Equal((378.00m, 37.80m, 0.10m), (totals.Lines[0].Base, totals.Lines[0].Discounts[0].Amount, totals.Lines[0].Discounts[0].Fraction));
        Assert.Equal([new(Full, 1112.00m, 211.28m), new(Reduced, 34.90m, 2.44m)], totals.VatAmounts);
        Assert.Equal((1146.90m, 1146.90m, 213.72m, 1360.62m, 1360.62m), (totals.LineTotal, totals.Net, totals.Vat, totals.Gross, totals.Due));
    }

    [Fact]
    public void Half_cents_go_away_from_zero() =>
        Assert.Equal([13.46m, -13.46m], Totals(Line(1, 13.455m, Full), Line(-1, 13.455m, Full)).Lines.Select(l => l.Net));

    [Fact]
    public void Prices_can_be_per_hundred() => Assert.Equal(37.38m, Totals(Line(1250, 2.99m, Full) with { PriceQuantity = 100 }).Net);

    [Fact]
    public void Discounts_and_charges_of_a_line_refer_to_quantity_times_price()
    {
        var line = Totals(Line(3, 33.33m, Full) with { Discounts = [Adjustment.Percent(0.1m, "a"), Adjustment.Fixed(5.005m, "b")], Charges = [Adjustment.Percent(0.5m, "c")] }).Lines[0];
        // 99.99 - 10.00 - 5.01 + 50.00
        Assert.Equal((99.99m, 134.98m), (line.Base, line.Net));
        Assert.Equal([(10.00m, 99.99m), (5.01m, 99.99m), (50.00m, 99.99m)], line.Discounts.Concat(line.Charges).Select(a => (a.Amount, a.Base)));
    }

    [Fact]
    public void Vat_is_calculated_per_rate_not_per_line() =>
        Assert.Equal(0.64m, Totals(Line(1, 1.13m, Full), Line(1, 1.13m, Full), Line(1, 1.13m, Full)).Vat);

    [Fact]
    public void A_percentage_off_everything_is_split_by_rate()
    {
        var totals = (Example with { Lines = [Line(1, 50, Reduced), Line(1, 100, Full)], Discounts = [Adjustment.Percent(0.05m, "Treue")] }).GetTotals();
        Assert.Equal([(5.00m, 100m, Full), (2.50m, 50m, Reduced)], totals.Discounts.Select(d => (d.Amount, d.Base, d.Vat)));
        Assert.Equal((150m, 7.50m, 142.50m), (totals.LineTotal, totals.DiscountTotal, totals.Net));
        Assert.Equal([18.05m, 3.33m], totals.VatAmounts.Select(v => v.Amount));
        Assert.Equal(163.88m, totals.Gross);
    }

    [Fact]
    public void A_percentage_can_refer_to_one_rate_only()
    {
        var totals = (Example with { Lines = [Line(1, 50, Reduced), Line(1, 100, Full)], Charges = [Adjustment.Percent(0.1m, "Extra", Reduced)] }).GetTotals();
        Assert.Equal((5.00m, 5.00m, 155.00m), (Assert.Single(totals.Charges).Amount, totals.ChargeTotal, totals.Net));
        Assert.Equal([100m, 55m], totals.VatAmounts.Select(v => v.Base));
    }

    [Fact]
    public void A_fixed_amount_belongs_to_the_only_rate_or_has_to_name_one()
    {
        var invoice = Example with { Lines = [Line(1, 100, Full)], Discounts = [Adjustment.Fixed(10, "Gutschein")] };
        Assert.Equal((90m, 17.10m), (invoice.GetTotals().Net, invoice.GetTotals().Vat));

        var error = Assert.Throws<InvoiceException>(() => (invoice with { Lines = [Line(1, 100, Full), Line(1, 50, Reduced)] }).GetTotals());
        Assert.Equal("BR-32", Assert.Single(error.Problems).Code);
        Assert.Contains("Gutschein", error.Message);
        var charge = Assert.Throws<InvoiceException>(() => (invoice with { Lines = [Line(1, 100, Full), Line(1, 50, Reduced)], Discounts = [], Charges = [Adjustment.Fixed(1, "Porto")] }).GetTotals());
        Assert.Equal("BR-37", Assert.Single(charge.Problems).Code);

        // A rate that no line has is allowed, for example for shipping.
        var shipping = (invoice with { Discounts = [], Charges = [Adjustment.Fixed(10, "Porto", Reduced)] }).GetTotals();
        Assert.Equal([new(Full, 100, 19), new(Reduced, 10, 0.70m)], shipping.VatAmounts);
    }

    [Fact]
    public void Paid_amounts_reduce_only_what_is_due()
    {
        var totals = (Example with { Lines = [Line(1, 100, Full)], Prepaid = 119 }).GetTotals();
        Assert.Equal((119m, 119m, 0m), (totals.Gross, totals.Prepaid, totals.Due));
        Assert.Equal(-1m, (Example with { Lines = [Line(1, 100, Full)], Prepaid = 120 }).GetTotals().Due);
    }

    [Fact]
    public void Currencies_without_decimals_have_none()
    {
        var totals = (Example with { Currency = "JPY", Lines = [Line(3, 33.5m, Vat.Standard(0.1m))] }).GetTotals();
        Assert.Equal((101m, 10m, 111m), (totals.Net, totals.Vat, totals.Gross));
        // The standard allows two decimals at most, although this currency has three.
        Assert.Equal(1.23m, (Example with { Currency = "KWD", Lines = [Line(1, 1.234m, Full)] }).GetTotals().Net);
    }

    /// <summary>With a public constructor, a new amount could not be added later without breaking programs that were already compiled.</summary>
    [Fact]
    public void Results_can_get_more_amounts_later() => Assert.All([typeof(InvoiceTotals), typeof(LineAmounts), typeof(AdjustmentAmount), typeof(VatAmount)], type =>
    {
        Assert.Empty(type.GetConstructors());
        Assert.Null(type.GetMethod("Deconstruct"));
    });

    [Fact]
    public void Categories_without_vat_are_listed_as_well()
    {
        var totals = Totals(Line(1, 10, Vat.Exempt("Because")), Line(1, 20, Vat.ReverseCharge), Line(1, 30, Full), Line(1, 40, Vat.Zero));
        Assert.Equal([("S", 30m, 5.70m), ("AE", 20m, 0m), ("E", 10m, 0m), ("Z", 40m, 0m)], totals.VatAmounts.Select(v => (v.Vat.Category, v.Base, v.Amount)));
    }
}
