using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Folikon.Samples;
using static Folikon.EInvoice.Tests.ModelTests;

namespace Folikon.EInvoice.Tests;

public class XmlTests
{
    private static readonly XNamespace Ram = "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100", Udt = "urn:un:unece:uncefact:data:standard:UnqualifiedDataType:100";

    /// <summary>The expected files were written by hand from the official schema, before the program existed.</summary>
    [Theory, InlineData("invoice-de"), InlineData("credit-note-en")]
    public void The_samples_give_the_expected_xml(string name)
    {
        var invoice = name == "invoice-de" ? EInvoiceSamples.German() : EInvoiceSamples.EnglishCreditNote();
        var expected = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "expected", name + ".xml")).ReplaceLineEndings("\n");
        Assert.Equal(expected, Encoding.UTF8.GetString(invoice.ToXml()));
    }

    /// <summary>Whoever uses nothing new gets the same data as before. A change on purpose changes this value.</summary>
    [Fact]
    public void The_data_do_not_change_by_accident()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (var seed = 0; seed < 2000; seed++) hash.AppendData(RandomInvoice.Create(seed).ToXml());
        Assert.Equal("E42E5549AF101C9E5A19B439DF5B11007201BC89FC86F5DDEC3BFECA93EF5809", Convert.ToHexString(hash.GetHashAndReset()));
    }

    [Fact]
    public void Values_that_were_not_given_leave_no_trace()
    {
        var plain = Example;
        var empty = plain with
        {
            Seller = plain.Seller with { TaxNumber = "", LegalInformation = " ", Number = "", ContactName = "", Phone = " ", Email = "" },
            Buyer = plain.Buyer with { VatId = "", Number = " ", Address = plain.Buyer.Address with { Line2 = "", Line3 = " ", Region = "" } },
            References = new() { Order = "", Buyer = " " },
            Lines = [plain.Lines[0] with { Description = "", Note = " ", Gtin = "", ArticleNumber = " " }],
            Payment = plain.Payment! with { Terms = " ", Iban = "", Bic = " ", Reference = "" },
        };
        Assert.Equal(plain.ToXml(), empty.ToXml());
        Assert.DoesNotContain("<ram:Description></ram:Description>", Encoding.UTF8.GetString(empty.ToXml()));
    }

    [Fact]
    public void An_invoice_without_delivery_details_still_has_the_section()
    {
        var xml = Parse(Example with { DeliveryDate = null });
        Assert.Empty(Assert.Single(xml.Descendants(Ram + "ApplicableHeaderTradeDelivery")).Nodes());
    }

    [Fact]
    public void Prices_and_quantities_keep_all_their_decimals()
    {
        var line = Example.Lines[0] with { UnitPrice = 0.02355m, Quantity = 1250.5000m, PriceQuantity = 100, Vat = Vat.Standard(0.055m) };
        var xml = Parse(Example with { Lines = [line, line with { UnitPrice = 5m, PriceQuantity = 1, Quantity = -3 }] });
        Assert.Equal(["0.02355", "5.00"], xml.Descendants(Ram + "ChargeAmount").Select(e => e.Value));
        Assert.Equal(["1250.5", "-3"], xml.Descendants(Ram + "BilledQuantity").Select(e => e.Value));
        Assert.Equal(("100", "H87"), (Assert.Single(xml.Descendants(Ram + "BasisQuantity")).Value, xml.Descendants(Ram + "BasisQuantity").Single().Attribute("unitCode")!.Value));
        Assert.All(xml.Descendants(Ram + "RateApplicablePercent"), e => Assert.Equal("5.50", e.Value));
    }

    [Fact]
    public void Nothing_due_means_no_payment_details()
    {
        var invoice = EInvoiceSamples.German() with { Prepaid = 1360.62m };
        var xml = Parse(invoice);
        Assert.Empty(xml.Descendants(Ram + "SpecifiedTradeSettlementPaymentMeans").Concat(xml.Descendants(Ram + "SpecifiedTradePaymentTerms")).Concat(xml.Descendants(Ram + "PaymentReference")));
        Assert.Equal(("1360.62", "0.00"), (xml.Descendants(Ram + "TotalPrepaidAmount").Single().Value, xml.Descendants(Ram + "DuePayableAmount").Single().Value));
        // Terms in the seller's own words always stay.
        Assert.Equal("Danke!", Parse(invoice with { Payment = new() { Terms = "Danke!", Iban = "DE89370400440532013000" } }).Descendants(Ram + "SpecifiedTradePaymentTerms").Single().Value.Trim());
    }

    [Fact]
    public void Other_currencies_are_not_paid_by_sepa_transfer()
    {
        var invoice = EInvoiceSamples.German();
        Assert.Equal(["58", "30"], new[] { invoice, invoice with { Currency = "SEK" } }.Select(i => Parse(i).Descendants(Ram + "SpecifiedTradeSettlementPaymentMeans").Single().Element(Ram + "TypeCode")!.Value));
    }

    [Theory]
    [InlineData("de-AT", "Steuerschuldnerschaft des Leistungsempfängers", "Steuerfreie innergemeinschaftliche Lieferung", "Steuerfreie Ausfuhrlieferung", "Zahlbar bis 27.01.2027 ohne Abzug.")]
    [InlineData("fr-BE", "Autoliquidation", "Livraison intracommunautaire exonérée de TVA", "Exportation exonérée de TVA", "Payable au plus tard le 27/01/2027.")]
    [InlineData("en-IE", "Reverse charge", "Intra-Community supply, exempt from VAT", "Export outside the EU, exempt from VAT", "Payable by 27/01/2027 without deduction.")]
    public void Standard_texts_are_in_the_language_of_the_invoice(string culture, string reverse, string supply, string export, string terms)
    {
        var xml = Parse(Complete(culture));
        Assert.Equal([reverse, export, supply], xml.Descendants(Ram + "ExemptionReason").Select(e => e.Value));
        Assert.Equal(terms, xml.Descendants(Ram + "SpecifiedTradePaymentTerms").Single().Element(Ram + "Description")!.Value);
    }

    /// <summary>The standard accepts the codes alone, and the due date as a date.</summary>
    [Fact]
    public void Languages_without_texts_use_the_codes()
    {
        var xml = Parse(Complete("it-IT"));
        Assert.Empty(xml.Descendants(Ram + "ExemptionReason"));
        Assert.Equal(["VATEX-EU-AE", "VATEX-EU-G", "VATEX-EU-IC"], xml.Descendants(Ram + "ExemptionReasonCode").Select(e => e.Value));
        Assert.Equal("20270127", xml.Descendants(Ram + "SpecifiedTradePaymentTerms").Single().Value.Trim());
    }

    [Fact]
    public void Something_outside_the_scope_of_vat_has_no_rate()
    {
        var invoice = Example with { Seller = Example.Seller with { VatId = null, CompanyId = new("HRB 1") }, Lines = [Example.Lines[0] with { Vat = Vat.OutsideScope("Nicht steuerbar") }] };
        var xml = Parse(invoice);
        Assert.Empty(xml.Descendants(Ram + "RateApplicablePercent"));
        Assert.Equal(("Nicht steuerbar", "VATEX-EU-O"), (xml.Descendants(Ram + "ExemptionReason").Single().Value, xml.Descendants(Ram + "ExemptionReasonCode").Single().Value));
    }

    [Fact]
    public void Line_breaks_are_the_same_on_every_system()
    {
        var bytes = (Example with { Notes = [new("a\r\nb")], Seller = Example.Seller with { LegalInformation = "c\rd" } }).ToXml();
        Assert.DoesNotContain((byte)'\r', bytes);
        Assert.DoesNotContain("&#x", Encoding.UTF8.GetString(bytes));
        Assert.NotEqual(0xEF, bytes[0]);
    }

    private static Invoice Complete(string culture) => Example with
    {
        Culture = culture,
        Buyer = Example.Buyer with { VatId = "ATU12345678" },
        DeliveryPlace = new(new("Weg 1", "1010", "Wien", "AT")),
        Lines = [.. new[] { Vat.ReverseCharge, Vat.IntraEuSupply, Vat.Export }.Select(v => Example.Lines[0] with { Vat = v })],
    };

    private static XDocument Parse(Invoice invoice) => XDocument.Load(new MemoryStream(invoice.ToXml()));
}
