using System.Xml.Linq;
using Folikon.Core.Tests;
using Folikon.EInvoice.Checks;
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
        Assert.All(copies, copy =>
        {
            Assert.Equal((copy with { Payment = new() { Terms = "abc" } }).ToXml(), copy.ToXml());
            Assert.Equal(PageText(copy with { Payment = new() { Terms = "abc" } }), PageText(copy));
        });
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

    /// <summary>The number could be in the wrong place. Names have no such numbers, not even with a customer number behind them.</summary>
    [Theory, InlineData("4111111111111111"), InlineData("Erika Muster 4111 1111 1111 1111"), InlineData("4111-1111-1111-1111")]
    public void A_whole_card_number_is_not_a_holder(string holder)
    {
        var error = Assert.Throws<ArgumentException>(() => new PaymentCard("1111") { Holder = holder });
        Assert.Equal("Holder", error.ParamName);
        Assert.DoesNotContain("4111", error.Message);
        Assert.Equal("Fuhrpark 2 (K-10482)", (new PaymentCard("1111") { Holder = "Fuhrpark 2 (K-10482)" }).Holder);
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

    [Theory]
    [InlineData("de-DE", "Wird abgebucht", "Abbuchung am", "Zahlung per Lastschrift", "Bitte überweisen Sie nichts.", "Mandatsreferenz", "Gläubiger-ID", "Ihr Konto", "Zu zahlen", "So zahlen Sie", "Bitte zahlen bis")]
    [InlineData("fr-FR", "Montant à prélever", "Prélèvement le", "Paiement par prélèvement", "Vous n’avez aucun virement à faire.", "Référence du mandat", "Identifiant créancier", "Votre compte", "À payer", "Règlement", "À payer au plus tard le")]
    [InlineData("en-IE", "To be collected", "Collection date", "Payment by direct debit", "Please do not send a transfer.", "Mandate reference", "Creditor ID", "Your account", "Amount due", "How to pay", "Please pay by")]
    public void A_direct_debit_does_not_ask_for_a_transfer(string culture, string amount, string day, string heading, string sentence, string mandate, string creditor, string account, params string[] never)
    {
        var text = PageText(EInvoiceSamples.DirectDebit() with { Culture = culture });
        Assert.All([amount, day, heading, sentence, $"{mandate} M-10482-1", $"{creditor} DE98ZZZ09999999999", $"{account} DE89 3704 0044 0532 0130 00"], t => Assert.Contains(PageCheck.Squeeze(t), text));
        Assert.All(never, t => Assert.DoesNotContain(PageCheck.Squeeze(t), text));
    }

    [Theory]
    [InlineData("de-DE", "Wird abgebucht", "Abbuchung am", "Zahlung mit Karte", "Bitte überweisen Sie nichts.", "Karte", "Karteninhaber", "Zu zahlen", "So zahlen Sie", "Bitte zahlen bis")]
    [InlineData("fr-FR", "Montant à débiter", "Débit le", "Paiement par carte", "Vous n’avez aucun virement à faire.", "Carte", "Titulaire", "À payer", "Règlement", "À payer au plus tard le")]
    [InlineData("en-IE", "To be charged", "Charge date", "Payment by card", "Please do not send a transfer.", "Card", "Cardholder", "Amount due", "How to pay", "Please pay by")]
    public void A_card_does_not_ask_for_a_transfer(string culture, string amount, string day, string heading, string sentence, string card, string holder, params string[] never)
    {
        var text = PageText(EInvoiceSamples.Card() with { Culture = culture });
        Assert.All([amount, day, heading, sentence, $"{card} … 1234", $"{holder} Erika Muster"], t => Assert.Contains(PageCheck.Squeeze(t), text));
        Assert.All(never, t => Assert.DoesNotContain(PageCheck.Squeeze(t), text));
    }

    [Theory]
    [InlineData("de-DE", "Mit Karte bezahlt", "Karte", "Zu zahlen", "Wird abgebucht", "Abbuchung am", "Zahlung mit Karte", "So zahlen Sie", "Bitte überweisen Sie nichts.")]
    [InlineData("fr-FR", "Payé par carte", "Carte", "À payer", "Montant à débiter", "Débit le", "Paiement par carte", "Règlement", "Vous n’avez aucun virement à faire.")]
    [InlineData("en-IE", "Paid by card", "Card", "Amount due", "To be charged", "Charge date", "Payment by card", "How to pay", "Please do not send a transfer.")]
    public void An_invoice_paid_by_card_says_so(string culture, string heading, string card, string due, params string[] never)
    {
        // A day that is left over from before is not shown either.
        var paid = EInvoiceSamples.PaidByCard();
        var text = PageText(paid with { Culture = culture, Payment = paid.Payment! with { DueDate = new(2027, 1, 4) } });
        Assert.All([heading, $"{card} … 1234", due], t => Assert.Contains(PageCheck.Squeeze(t), text));
        Assert.All(never, t => Assert.DoesNotContain(PageCheck.Squeeze(t), text));
    }

    [Fact]
    public void A_deposit_leaves_the_rest_to_be_collected()
    {
        var text = PageText(EInvoiceSamples.DirectDebit() with { Prepaid = 360.62m });
        // In the large type at the top, and below the totals.
        Assert.Equal(2, text.Split("Wirdabgebucht1.000,00€").Length - 1);
        Assert.DoesNotContain("Zuzahlen", text);
    }

    /// <summary>The words are longer than "Zu zahlen", and large amounts need room as well.</summary>
    [Theory, InlineData("de-DE", "Wird abgebucht"), InlineData("fr-FR", "Montant à prélever"), InlineData("en-IE", "To be collected")]
    public void The_rest_to_be_collected_stays_on_one_line(string culture, string label)
    {
        foreach (var quantity in new[] { 2, 200, 20_000, 2_000_000 })
        {
            var invoice = EInvoiceSamples.DirectDebit() with { Culture = culture, Prepaid = 100 };
            invoice = invoice with { Lines = [invoice.Lines[0] with { Quantity = quantity }] };
            using var pdf = new PdfInspector(invoice.ToPdf().ToArray());
            var lines = pdf.Pdf.GetPages().SelectMany(page => page.Letters.GroupBy(l => Math.Round(l.StartBaseLine.Y, 1)).Select(g => PageCheck.Squeeze(string.Concat(g.OrderBy(l => l.StartBaseLine.X).Select(l => l.Value)))));
            Assert.Contains(PageCheck.Squeeze(label + Formats.For(culture).Money(invoice.GetTotals().Due, "EUR")), lines);
        }
    }

    [Fact]
    public void Own_terms_replace_only_the_sentence()
    {
        var debit = EInvoiceSamples.DirectDebit();
        var text = PageText(debit with { Payment = debit.Payment! with { Terms = "Wir buchen in drei Tagen ab.", DueDate = null } });
        Assert.All(["ZahlungperLastschrift", "WirbuchenindreiTagenab.", "M-10482-1", "Wirdabgebucht"], t => Assert.Contains(t, text));
        Assert.All(["BitteüberweisenSienichts", "Abbuchungam"], t => Assert.DoesNotContain(t, text));
    }

    /// <summary>The first two are the examples of the Bundesbank, once with another business code, which does not count.</summary>
    [Theory, InlineData("DE98ZZZ09999999999", true), InlineData("DE98ABC09999999999", true), InlineData("DE99ZZZ09999999999", false), InlineData("DE98ZZZ09999999989", false)]
    public void Check_digits_of_a_creditor_id_find_typing_mistakes(string id, bool isRight)
    {
        Assert.True(CreditorId.HasForm(id));
        Assert.Equal(isRight, CreditorId.HasRightCheckDigits(id));
    }

    [Fact]
    public void A_typing_mistake_in_the_creditor_id_is_a_warning()
    {
        var debit = EInvoiceSamples.DirectDebit();
        var wrong = debit with { Payment = debit.Payment! with { DirectDebit = debit.Payment.DirectDebit! with { CreditorId = "DE99ZZZ09999999999" } } };
        var warning = Assert.Single(wrong.Check());
        Assert.Equal(("FOL132", true), (warning.Code, warning.IsWarning));
        Assert.Contains("Payment.DirectDebit.CreditorId", warning.Message);
        Assert.NotEmpty(wrong.ToXml());
    }

    /// <summary>Only SEPA has these rules, and SEPA only knows euros.</summary>
    [Fact]
    public void Other_currencies_have_other_numbers() =>
        Assert.Empty((EInvoiceSamples.DirectDebit() with { Currency = "CHF", Payment = new() { DueDate = new(2027, 1, 27), DirectDebit = new("Größe 1", "123456") } }).Check());

    /// <summary>What is not written cannot be wrong. Otherwise, whoever makes a credit note as a copy would have to clean it first.</summary>
    [Fact]
    public void Copies_are_not_checked()
    {
        var debit = EInvoiceSamples.DirectDebit();
        var gross = debit.GetTotals().Gross;
        var payment = new Payment
        {
            Terms = "abc", Iban = "DE89370400440532013000", EarlyPayments = [new(debit.Date.AddDays(7), 0.02m)], Card = new("1234"),
            DirectDebit = new(new('ö', 40), "1") { Iban = "DE1" },
        };
        Assert.All([debit with { Kind = InvoiceKind.CreditNote, PrecedingInvoices = [new("1")], Payment = payment }, debit with { Prepaid = gross, Payment = payment }, debit with { Prepaid = gross + 1, Payment = payment }],
            copy => Assert.Empty(copy.Check()));
        var authority = EInvoiceSamples.Authority();
        Assert.Empty((authority with { Kind = InvoiceKind.CreditNote, PrecedingInvoices = [new("1")], Payment = payment with { DirectDebit = new("M-1", "DE98ZZZ09999999999") } }).CheckXRechnung());
        Assert.Contains((debit with { Payment = payment }).Check(), p => !p.IsWarning);
    }

    /// <summary>No message may ask for something that is the next mistake.</summary>
    [Fact]
    public void Following_the_messages_leads_to_a_valid_invoice()
    {
        var debit = EInvoiceSamples.DirectDebit();
        var invoice = debit with { Payment = debit.Payment! with { DueDate = null, Iban = "DE89370400440532013000", Bic = "MUSTDEFFXXX", EarlyPayments = [new(debit.Date.AddDays(7), 0.02m)] } };
        Assert.Equal(["BR-CO-25", "FOL130", "FOL133"], Codes());
        invoice = invoice with { Payment = invoice.Payment! with { DueDate = new(2027, 1, 27) } };
        invoice = invoice with { Payment = invoice.Payment! with { Iban = null } };
        invoice = invoice with { Payment = invoice.Payment! with { EarlyPayments = [] } };
        Assert.Equal(["BR-50"], Codes());
        invoice = invoice with { Payment = invoice.Payment! with { Bic = null } };
        Assert.Empty(invoice.Check());

        // An XRechnung needs the buyer's IBAN, so leaving it out would be the next mistake there.
        var other = invoice with { Payment = invoice.Payment! with { DirectDebit = invoice.Payment!.DirectDebit! with { Iban = "GB 20-00-00 55779911" } } };
        Assert.Contains("leave it out", Assert.Single(other.Check()).Message);
        var authority = Assert.Single((EInvoiceSamples.Authority() with { Payment = other.Payment }).CheckXRechnung());
        Assert.Equal("FOL101", authority.Code);
        Assert.Contains("needs it", authority.Message);
        Assert.DoesNotContain("leave it out", authority.Message);
        // It belongs to somebody else, and messages end up in log files.
        Assert.Contains("'GB20…9911'", authority.Message);
        Assert.DoesNotContain("55779911", authority.Message);

        IEnumerable<string> Codes() => invoice.Check().Select(p => p.Code).Order(StringComparer.Ordinal);
    }

    /// <summary>Above all, there is no warning that the account for a transfer is missing.</summary>
    [Fact]
    public void An_XRechnung_knows_who_collects_the_money()
    {
        var good = EInvoiceSamples.Authority();
        (string Code, Invoice Invoice)[] all =
        [
            ("59", good with { Payment = EInvoiceSamples.DirectDebit().Payment }),
            ("48", good with { Payment = EInvoiceSamples.Card().Payment }),
            ("48", good with { Payment = EInvoiceSamples.PaidByCard().Payment, Prepaid = good.GetTotals().Gross }),
        ];
        Assert.All(all, a =>
        {
            Assert.Empty(a.Invoice.CheckXRechnung());
            var settlement = XDocument.Load(new MemoryStream(a.Invoice.ToXRechnung())).Descendants(Ram + "ApplicableHeaderTradeSettlement").Single();
            Assert.Equal($"TypeCode: {a.Code}", Leaves(Means(settlement))[0]);
        });
        // Discounts for paying early have lines of their own there, but make no more sense.
        Assert.Equal("FOL133", Assert.Single((good with { Payment = EInvoiceSamples.DirectDebit().Payment! with { EarlyPayments = good.Payment!.EarlyPayments } }).CheckXRechnung()).Code);
    }

    /// <summary>What is on the pages, without any spaces, because lines can end anywhere.</summary>
    private static string PageText(Invoice invoice)
    {
        using var pdf = new PdfInspector(invoice.ToPdf().ToArray());
        return PageCheck.Squeeze(string.Concat(pdf.Pdf.GetPages().Select(p => p.Text)));
    }

    private static XElement Settlement(Invoice invoice) => XDocument.Load(new MemoryStream(invoice.ToXml())).Descendants(Ram + "ApplicableHeaderTradeSettlement").Single();

    private static XElement? Means(XElement settlement) => settlement.Elements(Ram + "SpecifiedTradeSettlementPaymentMeans").SingleOrDefault();

    private static XElement? Terms(XElement settlement) => settlement.Elements(Ram + "SpecifiedTradePaymentTerms").SingleOrDefault();

    /// <summary>All values below an element, with their names.</summary>
    private static List<string> Leaves(XElement? element) => [.. element!.Descendants().Where(e => !e.HasElements).Select(e => $"{e.Name.LocalName}: {e.Value}")];
}
