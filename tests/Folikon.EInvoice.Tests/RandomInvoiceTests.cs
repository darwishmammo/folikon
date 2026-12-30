using System.Globalization;
using System.Xml.Linq;
using Folikon.Samples;

namespace Folikon.EInvoice.Tests;

public class RandomInvoiceTests
{
    private static readonly XNamespace Ram = "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100";

    /// <summary>Calculates everything again from the numbers in the XML. This does not use the calculation of Folikon, which could be wrong.</summary>
    [Fact]
    public void Amounts_obey_every_rule()
    {
        var categories = new HashSet<string>();
        Parallel.For(0, 2000, seed =>
        {
            var invoice = RandomInvoice.Create(seed);
            Assert.True(!invoice.Check().Any(p => !p.IsWarning), $"Seed {seed}: {string.Join("; ", invoice.Check())}");
            var problems = FindWrongAmounts(XDocument.Load(new MemoryStream(invoice.ToXml())), invoice.Currency == "JPY" ? 0 : 2);
            Assert.True(problems.Count == 0, $"Seed {seed}: {string.Join("; ", problems)}");
            lock (categories) categories.UnionWith(invoice.Lines.Select(l => l.Vat.Category));
        });
        Assert.Equal(["AE", "E", "G", "K", "O", "S", "Z"], categories.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Amounts_of_an_XRechnung_obey_every_rule() => Parallel.For(0, 2000, seed =>
    {
        var invoice = RandomInvoice.CreateXRechnung(seed);
        Assert.True(!invoice.CheckXRechnung().Any(p => !p.IsWarning), $"Seed {seed}: {string.Join("; ", invoice.CheckXRechnung())}");
        var problems = FindWrongAmounts(XDocument.Load(new MemoryStream(invoice.ToXRechnung())), decimals: 2);
        Assert.True(problems.Count == 0, $"Seed {seed}: {string.Join("; ", problems)}");
    });

    [Fact]
    public void Everything_in_the_xml_is_on_the_page()
    {
        Parallel.For(0, 100, new() { MaxDegreeOfParallelism = 4 }, seed =>
        {
            var invoice = RandomInvoice.Create(seed);
            var missing = PageCheck.FindMissing(invoice, invoice.ToPdf().ToArray());
            Assert.True(missing.Count == 0, $"Seed {seed}, {invoice.Culture}:\n{string.Join("\n", missing)}");
        });
    }

    private static List<string> FindWrongAmounts(XDocument xml, int decimals)
    {
        var problems = new List<string>();
        var lineSums = new Dictionary<(string Category, decimal Rate), decimal>();
        decimal lineTotal = 0;
        foreach (var line in xml.Descendants(Ram + "IncludedSupplyChainTradeLineItem"))
        {
            var settlement = line.Element(Ram + "SpecifiedLineTradeSettlement")!;
            var basis = Round(Get(line, "ChargeAmount") * Get(line, "BilledQuantity") / (line.Descendants(Ram + "BasisQuantity").Any() ? Get(line, "BasisQuantity") : 1));
            var net = basis;
            foreach (var adjustment in settlement.Elements(Ram + "SpecifiedTradeAllowanceCharge")) net += Adjustment(adjustment, basis);
            var stated = Get(settlement, "LineTotalAmount");
            Expect("line", net, stated);
            lineTotal += stated;
            Add(settlement.Element(Ram + "ApplicableTradeTax")!, stated);
        }

        var header = xml.Descendants(Ram + "ApplicableHeaderTradeSettlement").Single();
        var totals = header.Element(Ram + "SpecifiedTradeSettlementHeaderMonetarySummation")!;
        Expect("BR-CO-10", lineTotal, Get(totals, "LineTotalAmount"));
        decimal discounts = 0, charges = 0;
        foreach (var adjustment in header.Elements(Ram + "SpecifiedTradeAllowanceCharge").ToList())
        {
            // The basis of a percentage is the sum of the lines with the same VAT, which must not contain other adjustments.
            var amount = Adjustment(adjustment, null);
            if (IsDiscount(adjustment)) discounts -= amount;
            else charges += amount;
            Add(adjustment.Element(Ram + "CategoryTradeTax")!, amount);
        }
        Expect("BR-CO-11", discounts, GetOr0(totals, "AllowanceTotalAmount"));
        Expect("BR-CO-12", charges, GetOr0(totals, "ChargeTotalAmount"));
        Expect("BR-CO-13", lineTotal - discounts + charges, Get(totals, "TaxBasisTotalAmount"));

        var vats = header.Elements(Ram + "ApplicableTradeTax").ToList();
        Expect("number of VAT rows", lineSums.Count, vats.Count);
        foreach (var vat in vats)
        {
            Expect("BR-S-08", lineSums[Key(vat)], Get(vat, "BasisAmount"));
            Expect("BR-CO-17", Round(Get(vat, "BasisAmount") * Key(vat).Rate / 100), Get(vat, "CalculatedAmount"));
        }
        Expect("BR-CO-14", vats.Sum(v => Get(v, "CalculatedAmount")), Get(totals, "TaxTotalAmount"));
        Expect("BR-CO-15", Get(totals, "TaxBasisTotalAmount") + Get(totals, "TaxTotalAmount"), Get(totals, "GrandTotalAmount"));
        Expect("BR-CO-16", Get(totals, "GrandTotalAmount") - GetOr0(totals, "TotalPrepaidAmount"), Get(totals, "DuePayableAmount"));
        return problems;

        decimal Adjustment(XElement adjustment, decimal? basis)
        {
            var amount = Get(adjustment, "ActualAmount");
            if (adjustment.Element(Ram + "CalculationPercent") is { } percent)
            {
                Expect("percentage", Round(Get(adjustment, "BasisAmount") * Parse(percent) / 100), amount);
                if (basis is { } expected) Expect("basis", expected, Get(adjustment, "BasisAmount"));
            }
            return IsDiscount(adjustment) ? -amount : amount;
        }
        static bool IsDiscount(XElement adjustment) => adjustment.Element(Ram + "ChargeIndicator")!.Value.Trim() == "false";
        void Add(XElement vat, decimal amount) => lineSums[Key(vat)] = lineSums.GetValueOrDefault(Key(vat)) + amount;
        static (string, decimal Rate) Key(XElement vat) => (vat.Element(Ram + "CategoryCode")!.Value, GetOr0(vat, "RateApplicablePercent"));
        void Expect(string rule, decimal expected, decimal actual) { if (expected != actual) problems.Add($"{rule}: {actual} instead of {expected}"); }
        static decimal Get(XElement parent, string name) => Parse(parent.Descendants(Ram + name).First());
        static decimal GetOr0(XElement parent, string name) => parent.Element(Ram + name) is { } element ? Parse(element) : 0;
        static decimal Parse(XElement element) => decimal.Parse(element.Value, NumberStyles.Number, CultureInfo.InvariantCulture);

        // Written in another way than in Folikon: add half and cut off.
        decimal Round(decimal value)
        {
            decimal factor = decimals == 0 ? 1 : 100;
            return Math.Truncate(value * factor + (value < 0 ? -0.5m : 0.5m)) / factor;
        }
    }
}
