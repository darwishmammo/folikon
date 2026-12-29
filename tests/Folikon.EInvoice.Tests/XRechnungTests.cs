using System.Xml.Linq;
using Folikon.EInvoice.Checks;
using Folikon.Samples;

namespace Folikon.EInvoice.Tests;

/// <summary>What is different in an XRechnung. The official rules run in the conformance tests.</summary>
public class XRechnungTests
{
    private static readonly XNamespace Ram = "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100";

    private static readonly Invoice Good = EInvoiceSamples.Authority();

    public static IEnumerable<TheoryDataRow<int>> Mistakes => BrokenInvoices.XRechnung.Select((b, i) => new TheoryDataRow<int>(i) { TestDisplayName = $"XRechnung: {b.Code} {b.Name}".Trim() });

    [Theory, MemberData(nameof(Mistakes))]
    public void Each_mistake_is_reported_with_its_rule(int index)
    {
        var (code, hint, invoice, _, _) = BrokenInvoices.XRechnung[index];
        var error = Assert.Single(invoice.CheckXRechnung(), p => !p.IsWarning);
        Assert.Equal(code, error.Code);
        Assert.Contains(hint, error.Message);
        Assert.Equal([error], Assert.Throws<InvoiceException>(() => invoice.ToXRechnung()).Problems);
        // Only an XRechnung needs it. French details need more, but that is another matter.
        if (invoice.France is null) Assert.DoesNotContain(invoice.Check(), p => !p.IsWarning);
    }

    [Fact]
    public void A_good_one_has_no_problems() => Assert.Empty(Good.CheckXRechnung());

    /// <summary>The official rules then only say that there is no contact.</summary>
    [Fact]
    public void Everything_that_is_missing_is_named_at_once()
    {
        var invoice = EInvoiceSamples.German() with { Seller = EInvoiceSamples.German().Seller with { Phone = null, Email = null }, References = new() };
        Assert.Equal(["BR-DE-15", "BR-DE-5", "BR-DE-6", "BR-DE-7", "PEPPOL-EN16931-R010", "PEPPOL-EN16931-R020"], invoice.CheckXRechnung().Select(p => p.Code).Order(StringComparer.Ordinal));
        Assert.Empty(invoice.Check());
    }

    /// <summary>The first is the example of the specification, the others are from real life and from the official test files.</summary>
    [Theory, InlineData("04011000-1234512345-06"), InlineData("991-01484-64"), InlineData("90000000-03083-72"), InlineData("04011000-abc1-68")]
    public void Right_check_digits(string id) => Assert.True(LeitwegId.IsValid(id));

    [Theory, InlineData("04011000-1234512345-07"), InlineData("04011000-1234512354-06"), InlineData("0401100-1234512345-06"), InlineData("04011000"), InlineData("04011000-1234512345-06\n"), InlineData("")]
    public void Wrong_ones(string id) => Assert.False(LeitwegId.IsValid(id));

    /// <summary>Companies and authorities can use numbers of their own.</summary>
    [Theory, InlineData("2026-117-12"), InlineData("KST 4400"), InlineData("K-10482"), InlineData("4500012345"), InlineData("04011000-abc1-68")]
    public void Other_references_are_left_alone(string reference) => Assert.Empty((Good with { References = new() { Buyer = reference } }).CheckXRechnung());

    [Fact]
    public void Things_to_look_at_do_not_stop_the_invoice()
    {
        AssertWarning("BR-DE-27", "Seller.Phone", Good with { Seller = Good.Seller with { Phone = "siehe Website" } });
        AssertWarning("BR-DE-28", "Seller.Email", Good with { Seller = Good.Seller with { Email = "rechnung@muster" } });
        AssertWarning("FOL126", "References.Buyer", Good with { References = new() { Buyer = "04011000-1234512345-60" } });
        AssertWarning("FOL126", "Buyer.ElectronicAddress", Good with { Buyer = Good.Buyer with { ElectronicAddress = ElectronicAddress.LeitwegId("04011000-1234512345-60") } });
        AssertWarning("FOL126", "2 to 12 digits", Good with { Buyer = Good.Buyer with { ElectronicAddress = ElectronicAddress.LeitwegId("4011000-1234512345-06") } });
        AssertWarning("FOL127", "Payment.Iban", Good with { Payment = new() { DueDate = new(2027, 1, 27) } });
        AssertWarning("FOL128", "about 16.1 MB", Good with { SupportingDocuments = [new("a.pdf", new byte[7_000_000]), new("b.pdf", new byte[5_000_000])] });
        // Long invoices need room as well: about 1,400 characters for each line.
        AssertWarning("FOL128", "about 18", Good with { Lines = [.. Enumerable.Repeat(Good.Lines[0], 12_000)], SupportingDocuments = [new("a.pdf", new byte[1_000_000])] });
        AssertWarning("FOL128", "201 supporting documents", Good with { SupportingDocuments = [.. Enumerable.Range(1, 201).Select(i => new SupportingDocument($"{i}.pdf", [1]))] });
        // Codes that the validator of the authorities does not know yet.
        AssertWarning("FOL129", "Buyer.Address.Country", Good with { Buyer = Good.Buyer with { Address = Good.Buyer.Address with { Country = "SS" } } });
        AssertWarning("FOL129", "DeliveryPlace.Address.Country", Good with { DeliveryPlace = new(new("Road 1", "1", "Juba", "SS")) });
        AssertWarning("FOL129", "Buyer.VatId", Good with { Buyer = Good.Buyer with { VatId = "SS123" } });
        AssertWarning("FOL129", "Currency", Good with { Currency = "STN" });
        AssertWarning("FOL129", "Seller.CompanyId", Good with { Seller = Good.Seller with { CompanyId = new("1", "0249") } });
        AssertWarning("FOL129", "Buyer.ElectronicAddress", Good with { Buyer = Good.Buyer with { ElectronicAddress = new("1", "9960") } });
        AssertWarning("FOL129", "VATEX-ES-N1", Good with { Lines = [new("a", 1, Unit.Piece, 10, Vat.Exempt("b", "VATEX-ES-N1"))] });

        // In the file, four characters stand for three bytes.
        Assert.Empty((Good with { SupportingDocuments = [new("a.pdf", new byte[10_000_000])] }).CheckXRechnung());
        // Nothing has to be paid, so nobody needs an account.
        Assert.Empty((Good with { Prepaid = Good.GetTotals().Gross, Payment = null }).CheckXRechnung());

        static void AssertWarning(string code, string hint, Invoice invoice)
        {
            var warning = Assert.Single(invoice.CheckXRechnung());
            Assert.Equal((code, true), (warning.Code, warning.IsWarning));
            Assert.Contains(hint, warning.Message);
            Assert.NotEmpty(invoice.ToXRechnung());
            Assert.Empty(invoice.Check());
        }
    }

    [Fact]
    public void The_file_says_what_it_is()
    {
        var context = Parse(Good.ToXRechnung()).Root!.Elements().First();
        Assert.Equal(
        [
            ("BusinessProcessSpecifiedDocumentContextParameter", "urn:fdc:peppol.eu:2017:poacc:billing:01:1.0"),
            ("GuidelineSpecifiedDocumentContextParameter", "urn:cen.eu:en16931:2017#compliant#urn:xeinkauf.de:kosit:xrechnung_3.0"),
        ], context.Elements().Select(e => (e.Name.LocalName, e.Element(Ram + "ID")!.Value)));
    }

    /// <summary>After the days and the percentage, German programs expect the sign # and a line break, also at the end.</summary>
    [Fact]
    public void Discounts_for_paying_early_have_lines_for_programs()
    {
        var sentence = Terms(Good.ToXml());
        Assert.Contains("07.01.2027", sentence);
        Assert.Equal(sentence + "\n#SKONTO#TAGE=10#PROZENT=2.00#\n", Terms(Good.ToXRechnung()));

        var two = Good with { Payment = Good.Payment! with { EarlyPayments = [new(Good.Date, 0.0325m), new(new(2027, 1, 7), 0.02m)] } };
        Assert.EndsWith(".\n#SKONTO#TAGE=0#PROZENT=3.25#\n#SKONTO#TAGE=10#PROZENT=2.00#\n", Terms(two.ToXRechnung()), StringComparison.Ordinal);

        var none = Good with { Payment = Good.Payment! with { EarlyPayments = [] } };
        Assert.Equal(Terms(none.ToXml()), Terms(none.ToXRechnung()));
    }

    /// <summary>The lines for programs need no language, and stand beside own words. A PDF has no such lines, so there it is a mistake.</summary>
    [Fact]
    public void Discounts_are_possible_in_every_language_and_with_own_terms()
    {
        Assert.Equal("#SKONTO#TAGE=10#PROZENT=2.00#\n", Terms((Good with { Culture = "nl-NL" }).ToXRechnung()));
        Assert.Equal("Bitte pünktlich.\n#SKONTO#TAGE=10#PROZENT=2.00#\n", Terms((Good with { Payment = Good.Payment! with { Terms = "Bitte pünktlich." } }).ToXRechnung()));
        Assert.Equal("FOL106", Assert.Single((Good with { Culture = "nl-NL" }).Check()).Code);
        Assert.Equal("FOL104", Assert.Single((Good with { Payment = Good.Payment! with { Terms = "Bitte pünktlich." } }).Check()).Code);
    }

    /// <summary>For example for a discount on a part of the invoice, which only the buyer's program has to understand.</summary>
    [Theory]
    [InlineData("A\n#SKONTO#TAGE=14#PROZENT=2.00# \t\nB", "A\n#SKONTO#TAGE=14#PROZENT=2.00#\nB")]
    [InlineData("Zahlbar sofort.\r\n#SKONTO#TAGE=7#PROZENT=3.00#BASISBETRAG=100.00#\r\n", "Zahlbar sofort.\n#SKONTO#TAGE=7#PROZENT=3.00#BASISBETRAG=100.00#\n")]
    [InlineData("#SKONTO#TAGE=7#PROZENT=3.00#\nDanach ohne Abzug.", "#SKONTO#TAGE=7#PROZENT=3.00#\nDanach ohne Abzug.")]
    [InlineData("Zahlbar sofort.", "Zahlbar sofort.")]
    public void Own_terms_can_have_such_lines(string terms, string expected) =>
        Assert.Equal(expected, Terms((Good with { Payment = new() { Terms = terms, Iban = Good.Payment!.Iban } }).ToXRechnung()));

    [Fact]
    public void It_always_says_how_to_pay()
    {
        Assert.Equal(["TypeCode=58", "PayeePartyCreditorFinancialAccount=DE89370400440532013000"], Means(Good));
        Assert.Equal(["TypeCode=1"], Means(Good with { Payment = new() { Terms = "Auf unser Konto bei der Bank of Example, Nr. 123." } }));
    }

    /// <summary>Copies of an invoice often still have its details of payment.</summary>
    [Fact]
    public void Nobody_is_asked_to_pay_by_mistake()
    {
        Invoice[] all =
        [
            Good with { Prepaid = Good.GetTotals().Gross, Payment = Good.Payment! with { EarlyPayments = [new(Good.Date.AddDays(-5), 0.02m)] } },
            Good with { Kind = InvoiceKind.CreditNote, PrecedingInvoices = [new("2026-100")], Payment = Good.Payment! with { Terms = "Wir überweisen den Betrag." } },
        ];
        Assert.All(all, invoice =>
        {
            Assert.Equal(["TypeCode=1"], Means(invoice));
            Assert.DoesNotContain("#SKONTO#", Terms(invoice.ToXRechnung()) ?? "");
        });
    }

    [Fact]
    public void Without_vat_the_sum_has_the_rate_zero()
    {
        var invoice = Good with { Seller = Good.Seller with { VatId = null, TaxNumber = "22/815/08154", Number = "L-1" }, Lines = [new("Mitgliedsbeitrag", 1, Unit.Piece, 50, Vat.OutsideScope("Nicht steuerbar"))] };
        var taxes = Parse(invoice.ToXRechnung()).Descendants(Ram + "ApplicableTradeTax").ToDictionary(e => e.Parent!.Name.LocalName, e => e.Element(Ram + "RateApplicablePercent")?.Value);
        Assert.Equal(new() { ["SpecifiedLineTradeSettlement"] = null, ["ApplicableHeaderTradeSettlement"] = "0.00" }, taxes);
        Assert.Empty(Parse(invoice.ToXml()).Descendants(Ram + "RateApplicablePercent"));
    }

    /// <summary>It has no page, so it needs no texts from Folikon.</summary>
    [Fact]
    public void Every_language_is_possible()
    {
        var invoice = Good with { Culture = "nl-NL", Payment = Good.Payment! with { EarlyPayments = [] } };
        Assert.Null(Terms(invoice.ToXRechnung()));
    }

    [Fact]
    public void Supporting_documents_are_inside() =>
        Assert.Equal(["Stundenzettel.csv", "Foto.png"], Parse(Good.ToXRechnung()).Descendants(Ram + "AttachmentBinaryObject").Select(e => e.Attribute("filename")!.Value));

    [Fact]
    public void Nothing_is_written_if_something_is_missing()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "old");
            Assert.Equal("BR-02", Assert.Single(Assert.Throws<InvoiceException>(() => (Good with { Number = "" }).SaveXRechnung(path)).Problems).Code);
            Assert.Equal("old", File.ReadAllText(path));
            Good.SaveXRechnung(path);
            Assert.Equal(Good.ToXRechnung(), File.ReadAllBytes(path));
        }
        finally { File.Delete(path); }
    }

    /// <summary>As with a PDF: a full disk must not cost the old invoice, and nobody can read half of the new one.</summary>
    [Fact]
    public void The_old_file_stays_until_the_new_one_is_complete()
    {
        var folder = Directory.CreateTempSubdirectory("folikon").FullName;
        try
        {
            var path = Path.Combine(folder, "invoice.xml");
            File.WriteAllText(path, "old");
            Assert.Throws<IOException>(() => SafeFile.Write(path, stream =>
            {
                stream.WriteByte(1);
                throw new IOException("The disk is full.");
            }));
            Assert.Equal("old", File.ReadAllText(path));
            Assert.Equal(["invoice.xml"], Directory.GetFiles(folder).Select(Path.GetFileName));
            // This message comes from the same place, so XRechnungen are saved in this way.
            Assert.Contains("does not exist", Assert.Throws<DirectoryNotFoundException>(() => Good.SaveXRechnung(Path.Combine(folder, "a", "b.xml"))).Message);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    private static XDocument Parse(byte[] xml) => XDocument.Load(new MemoryStream(xml));

    private static string? Terms(byte[] xml) => Parse(xml).Descendants(Ram + "SpecifiedTradePaymentTerms").Elements(Ram + "Description").SingleOrDefault()?.Value;

    private static List<string> Means(Invoice invoice) =>
        [.. Parse(invoice.ToXRechnung()).Descendants(Ram + "SpecifiedTradeSettlementPaymentMeans").Single().Elements().Select(e => $"{e.Name.LocalName}={e.Value}")];
}
