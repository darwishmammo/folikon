using System.Xml.Linq;
using Folikon.Samples;

namespace Folikon.EInvoice.Tests;

/// <summary>What invoices between French companies need since September 2026. The official rules run in the conformance tests.</summary>
public class FrenchTests
{
    private static readonly XNamespace Ram = "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100";

    private static readonly Invoice Good = EInvoiceSamples.French(6);

    [Fact]
    public void The_details_are_in_the_data()
    {
        var xml = Parse(Good);
        Assert.Equal("M1", xml.Descendants(Ram + "BusinessProcessSpecifiedDocumentContextParameter").Single().Value.Trim());
        Assert.Equal(
        [
            ("PMD", "Pénalités de retard : trois fois le taux d’intérêt légal."),
            ("PMT", "Indemnité forfaitaire pour frais de recouvrement en cas de retard de paiement : 40 €."),
            ("AAB", "Pas d’escompte pour paiement anticipé."),
        ], Notes(xml));
    }

    [Fact]
    public void The_code_says_what_was_sold_and_whether_it_was_paid()
    {
        Assert.Equal("B1", Code(Good with { France = Good.France! with { Sale = FrenchSale.Goods } }));
        Assert.Equal("S1", Code(Good with { France = Good.France! with { Sale = FrenchSale.Services } }));
        var paid = Good with { France = Good.France! with { Sale = FrenchSale.Services, PaidOn = new(2026, 12, 19) }, Prepaid = Good.GetTotals().Gross };
        Assert.Equal("S2", Code(paid));
        // The rule BR-FR-CO-09 wants the day of payment where other invoices have the due date.
        Assert.Equal("20261219", Parse(paid).Descendants(Ram + "SpecifiedTradePaymentTerms").Single().Value.Trim());
        Assert.Equal("B4", Code(Good with { France = Good.France! with { Framework = "b4" } }));

        static string Code(Invoice invoice) => Parse(invoice).Descendants(Ram + "BusinessProcessSpecifiedDocumentContextParameter").Single().Value.Trim();
    }

    [Fact]
    public void The_note_about_discounts_follows_from_the_payment_terms()
    {
        var early = Good with { Payment = Good.Payment! with { EarlyPayments = [new(new(2027, 1, 7), 0.02m)] } };
        Assert.Contains("escompte de 2", Notes(Parse(early)).Single(n => n.Subject == "AAB").Text);
        Assert.Equal("Rien", Notes(Parse(early with { France = Good.France! with { EarlyPayment = "Rien" } })).Single(n => n.Subject == "AAB").Text);
    }

    /// <summary>Each of the three may appear only once (BR-FR-06).</summary>
    [Fact]
    public void A_note_of_your_own_replaces_the_usual_one()
    {
        var notes = Notes(Parse(Good with { Notes = [new("Merci !"), new("Frais : 40 €", "PMT")] }));
        Assert.Equal(["", "PMT", "PMD", "AAB"], notes.Select(n => n.Subject));
        Assert.Equal("Frais : 40 €", notes[1].Text);
    }

    public static IEnumerable<TheoryDataRow<int>> Mistakes => BrokenInvoices.French.Select((b, i) => new TheoryDataRow<int>(i) { TestDisplayName = $"{b.Code} {b.Name}".Trim() });

    [Theory, MemberData(nameof(Mistakes))]
    public void Each_mistake_is_reported_with_its_rule(int index)
    {
        var (code, hint, invoice, _, _) = BrokenInvoices.French[index];
        var error = Assert.Single(invoice.Check(), p => !p.IsWarning);
        Assert.Equal(code, error.Code);
        Assert.Contains(hint, error.Message);
    }

    [Fact]
    public void French_companies_are_told_about_the_reform()
    {
        var invoice = Good with { France = null };
        var warning = Assert.Single(invoice.Check());
        Assert.Equal(("FOL112", true), (warning.Code, warning.IsWarning));
        Assert.Contains("France", warning.Message);
        Assert.NotEmpty(invoice.ToXml());

        // Not for private customers and other countries.
        Assert.Empty((invoice with { Buyer = invoice.Buyer with { VatId = null } }).Check());
        Assert.Empty((invoice with { Buyer = invoice.Buyer with { VatId = "BE0123456789", Address = invoice.Buyer.Address with { Country = "BE" } } }).Check());
    }

    private static XDocument Parse(Invoice invoice) => XDocument.Load(new MemoryStream(invoice.ToXml()));

    private static List<(string Subject, string Text)> Notes(XDocument xml) =>
        [.. xml.Descendants(Ram + "ExchangedDocument").Concat(xml.Root!.Elements().Elements(Ram + "IncludedNote")).Where(e => e.Name == Ram + "IncludedNote").Select(n => (n.Element(Ram + "SubjectCode")?.Value ?? "", n.Element(Ram + "Content")!.Value))];
}
