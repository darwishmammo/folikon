using System.Xml.Linq;
using Folikon.Samples;

namespace Folikon.EInvoice.Tests;

/// <summary>Invoices whose money the seller collects, by direct debit or from a card. The worst mistake here is a buyer who pays twice.</summary>
public class CollectionTests
{
    private static readonly XNamespace Ram = "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100";

    [Fact]
    public void A_direct_debit_is_in_the_data()
    {
        var settlement = Settlement(EInvoiceSamples.DirectDebit());
        // The schema wants it first.
        Assert.Equal(("CreditorReferenceID", "DE98ZZZ09999999999"), (settlement.Elements().First().Name.LocalName, settlement.Elements().First().Value));
        Assert.Equal(["TypeCode: 59", "IBANID: DE89370400440532013000"], Leaves(Means(settlement)));
        Assert.Equal(["Description: Wir buchen 1.360,62\u00A0€ am 27.01.2027 von Ihrem Konto ab. Bitte überweisen Sie nichts.", "DateTimeString: 20270127", "DirectDebitMandateID: M-10482-1"], Leaves(Terms(settlement)));
        Assert.Empty(settlement.Elements(Ram + "PaymentReference"));
        Assert.Equal("PayerPartyDebtorFinancialAccount", Means(settlement)!.Elements().Last().Name.LocalName);
    }

    [Fact]
    public void A_card_is_in_the_data()
    {
        var card = Settlement(EInvoiceSamples.Card());
        Assert.Equal(["TypeCode: 48", "ID: 1234", "CardholderName: Erika Muster"], Leaves(Means(card)));
        Assert.Equal(["Description: We will charge €1,360.62 to your card on 04/01/2027. Please do not send a transfer.", "DateTimeString: 20270104"], Leaves(Terms(card)));
        // How it was paid is still worth knowing. When to pay is not.
        var paid = Settlement(EInvoiceSamples.PaidByCard());
        Assert.Equal(["TypeCode: 48", "ID: 1234"], Leaves(Means(paid)));
        Assert.Null(Terms(paid));
    }

    [Fact]
    public void Other_currencies_and_languages_are_possible()
    {
        var debit = EInvoiceSamples.DirectDebit();
        Assert.Equal("TypeCode: 49", Leaves(Means(Settlement(debit with { Currency = "CHF" })))[0]);
        Assert.Equal(["DateTimeString: 20270127", "DirectDebitMandateID: M-10482-1"], Leaves(Terms(Settlement(debit with { Culture = "nl-NL" }))));
    }

    [Fact]
    public void Own_terms_and_a_reference_are_possible()
    {
        var debit = EInvoiceSamples.DirectDebit();
        var settlement = Settlement(debit with { Payment = debit.Payment! with { Terms = "Wir buchen in drei Tagen ab.", DueDate = null, Reference = "Miete 1/27" } });
        Assert.Equal(["Description: Wir buchen in drei Tagen ab.", "DirectDebitMandateID: M-10482-1"], Leaves(Terms(settlement)));
        Assert.Equal("Miete 1/27", settlement.Element(Ram + "PaymentReference")?.Value);
    }

    /// <summary>Such invoices are often copies. Nobody should think that money is collected.</summary>
    [Fact]
    public void Copies_do_not_collect_anything()
    {
        var (debit, gross) = (EInvoiceSamples.DirectDebit(), EInvoiceSamples.DirectDebit().GetTotals().Gross);
        var both = debit.Payment! with { Card = new("1234"), Terms = "abc" };
        Invoice[] copies =
        [
            debit with { Kind = InvoiceKind.CreditNote, PrecedingInvoices = [new("1")], Payment = both },
            debit with { Prepaid = gross, Payment = debit.Payment with { Terms = "abc" } },
            debit with { Prepaid = gross + 1, Payment = both },
        ];
        Assert.All(copies, copy => Assert.Equal((copy with { Payment = new() { Terms = "abc" } }).ToXml(), copy.ToXml()));
    }

    [Theory, InlineData("987"), InlineData("9876543"), InlineData("4111111111111111"), InlineData("**** 9876"), InlineData("411111******1111"), InlineData("٩٨٧٦"), InlineData("")]
    public void Only_the_last_digits_of_a_card_are_accepted(string digits)
    {
        foreach (var create in new Func<PaymentCard>[] { () => new(digits), () => new PaymentCard("1234") with { LastDigits = digits } })
        {
            var error = Assert.Throws<ArgumentException>(() => { create(); });
            Assert.Contains("4 to 6 digits", error.Message);
            // It could be a whole number, which must not get into a log.
            if (digits.Length > 0) Assert.DoesNotContain(digits, error.Message);
        }
    }

    [Fact]
    public void Numbers_are_tidied()
    {
        var debit = new DirectDebit(" Ref a-1 ", "de98 zzz 0999 9999 999") { Iban = "de89 3704 0044 0532 0130 00" };
        Assert.Equal(("Ref a-1", "DE98ZZZ09999999999", "DE89370400440532013000"), (debit.MandateReference, debit.CreditorId, debit.Iban));
        Assert.Equal("123456", new PaymentCard(" 123456 ").LastDigits);
        Assert.Null((new PaymentCard("1234") { Holder = " " }).Holder);
        Assert.Null((debit with { Iban = "" }).Iban);
    }

    private static XElement Settlement(Invoice invoice) => XDocument.Load(new MemoryStream(invoice.ToXml())).Descendants(Ram + "ApplicableHeaderTradeSettlement").Single();

    private static XElement? Means(XElement settlement) => settlement.Elements(Ram + "SpecifiedTradeSettlementPaymentMeans").SingleOrDefault();

    private static XElement? Terms(XElement settlement) => settlement.Elements(Ram + "SpecifiedTradePaymentTerms").SingleOrDefault();

    /// <summary>All values below an element, with their names.</summary>
    private static List<string> Leaves(XElement? element) => [.. element!.Descendants().Where(e => !e.HasElements).Select(e => $"{e.Name.LocalName}: {e.Value}")];
}
