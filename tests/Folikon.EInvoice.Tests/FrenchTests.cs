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
        Assert.Equal("S2", Code(Good with { France = Good.France! with { Sale = FrenchSale.Services }, Prepaid = Good.GetTotals().Gross }));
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

    [Fact]
    public void Missing_French_details_are_named()
    {
        AssertError("BR-FR-01", "Number", Good with { Number = new string('1', 36) });
        AssertError("BR-FR-02", "Number", Good with { Number = "2026 1" });
        AssertError("BR-FR-02", "PrecedingInvoices[0]", Good with { PrecedingInvoices = [new("A#1")] });
        AssertError("BR-FR-05", "LatePaymentPenalties", Good with { France = Good.France! with { LatePaymentPenalties = " " } });
        AssertError("BR-FR-05", "RecoveryCosts", Good with { France = Good.France! with { RecoveryCosts = "" } });
        AssertError("BR-FR-08", "Framework", Good with { France = Good.France! with { Framework = "X1" } });
        AssertError("BR-FR-10", "Seller.CompanyId", Good with { Seller = Good.Seller with { CompanyId = null } });
        AssertError("BR-FR-10", "Seller.CompanyId", Good with { Seller = Good.Seller with { CompanyId = CompanyId.Siren("12345678") } });
        AssertError("BR-FR-10", "Seller.CompanyId", Good with { Seller = Good.Seller with { CompanyId = new("123456789") } });
        AssertError("BR-FR-32", "Buyer.CompanyId", Good with { Buyer = Good.Buyer with { CompanyId = CompanyId.Siren("98765432A") } });
        AssertError("BR-FR-12", "Buyer.ElectronicAddress", Good with { Buyer = Good.Buyer with { ElectronicAddress = null } });
        AssertError("BR-FR-13", "Seller.ElectronicAddress", Good with { Seller = Good.Seller with { ElectronicAddress = null } });
        AssertError("BR-FR-DEC-03", "Lines[0].UnitPrice", Good with { Lines = [Good.Lines[0] with { UnitPrice = 0.0123456m }, Good.Lines[1] with { UnitPrice = 0.123456m }] });
        AssertError("BR-FR-DEC-02", "Lines[1].Quantity", Good with { Lines = [Good.Lines[0] with { Quantity = 0.1234m }, Good.Lines[1] with { Quantity = 0.12345m }] });
        AssertError("BR-FR-16", "19", Good with { Lines = [Good.Lines[0] with { Vat = Vat.Standard(0.19m) }] });

        static void AssertError(string code, string hint, Invoice invoice)
        {
            var error = Assert.Single(invoice.Check(), p => !p.IsWarning);
            Assert.Equal(code, error.Code);
            Assert.Contains(hint, error.Message);
        }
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
