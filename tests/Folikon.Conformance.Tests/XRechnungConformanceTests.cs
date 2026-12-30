using System.Text;
using System.Text.RegularExpressions;
using Folikon.EInvoice;
using Folikon.EInvoice.Checks;
using Folikon.EInvoice.Xml;
using Folikon.Samples;

namespace Folikon.Conformance.Tests;

/// <summary>Checks XRechnungen with the validator of KoSIT, which German authorities use as well.</summary>
public class XRechnungConformanceTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>Otherwise all other tests here would prove nothing. The file is made by hand from the data of a ZUGFeRD invoice.</summary>
    [Fact]
    public async Task The_validator_tells_right_from_wrong()
    {
        var folder = TestDirectory.Create();
        var invoice = EInvoiceSamples.German();
        invoice = invoice with
        {
            Seller = invoice.Seller with { ContactName = "Anna Muster", ElectronicAddress = ElectronicAddress.Email("rechnung@muster.example") },
            Buyer = invoice.Buyer with { ElectronicAddress = ElectronicAddress.Email("post@gross.example") },
            References = new() { Buyer = "K-1" },
        };
        var good = Encoding.UTF8.GetString(invoice.ToXml())
            .Replace("urn:cen.eu:en16931:2017<", "urn:cen.eu:en16931:2017#compliant#urn:xeinkauf.de:kosit:xrechnung_3.0<", StringComparison.Ordinal)
            .Replace("<ram:GuidelineSpecifiedDocumentContextParameter>", "<ram:BusinessProcessSpecifiedDocumentContextParameter><ram:ID>urn:fdc:peppol.eu:2017:poacc:billing:01:1.0</ram:ID></ram:BusinessProcessSpecifiedDocumentContextParameter><ram:GuidelineSpecifiedDocumentContextParameter>", StringComparison.Ordinal);
        File.WriteAllText(Path.Combine(folder, "good.xml"), good);
        File.WriteAllText(Path.Combine(folder, "no-reference.xml"), Regex.Replace(good, "<ram:BuyerReference>.*?</ram:BuyerReference>", ""));
        File.WriteAllText(Path.Combine(folder, "schema.xml"), good.Replace("<ram:TypeCode>380</ram:TypeCode>", "<ram:Unknown>380</ram:Unknown>", StringComparison.Ordinal));

        var results = (await Kosit.ValidateAsync(folder, Cancellation)).ToDictionary(r => r.File);

        Assert.Equal(3, results.Count);
        Assert.True(results["good.xml"].IsAccepted, string.Join("\n", results["good.xml"].Messages));
        Assert.Empty(results["good.xml"].Codes);
        Assert.False(results["no-reference.xml"].IsAccepted);
        Assert.Equal(["BR-DE-15"], results["no-reference.xml"].Codes);
        Assert.False(results["schema.xml"].IsAccepted);
        Assert.Contains(":Unknown}", string.Concat(results["schema.xml"].Messages));
    }

    /// <summary>
    /// Our lists are newer than those of the validator. Whoever uses one of these codes gets a warning. If this fails after an
    /// update of the validator, it has learned some of them, and they can be removed from the warning.
    /// </summary>
    [Fact]
    public async Task Codes_that_the_validator_does_not_know_are_the_expected_ones()
    {
        (string Rule, IReadOnlySet<string> Ours, IReadOnlySet<string> Unknown)[] lists =
        [
            ("BR-CL-04", CodeLists.Currencies, UnknownCodes.Currencies), ("BR-CL-08", CodeLists.NoteSubjects, new HashSet<string>()), ("BR-CL-11", CodeLists.CompanySchemes, UnknownCodes.CompanySchemes),
            ("BR-CL-14", CodeLists.Countries, UnknownCodes.Countries), ("BR-CL-22", CodeLists.Exemptions, UnknownCodes.Exemptions), ("BR-CL-23", CodeLists.Units, new HashSet<string>()), ("BR-CL-25", CodeLists.AddressSchemes, UnknownCodes.AddressSchemes),
        ];
        var (expected, actual) = (new List<string>(), new List<string>());
        foreach (var (rule, ours, unknown) in lists)
        {
            var theirs = await Kosit.GetCodesAsync(rule, Cancellation);
            Assert.True(theirs.Count > 30, $"{rule}: only {theirs.Count} codes were found.");
            expected.Add($"{rule}: {string.Join(' ', unknown.Order(StringComparer.Ordinal))}");
            actual.Add($"{rule}: {string.Join(' ', ours.Except(theirs).Order(StringComparer.Ordinal))}");
        }
        Assert.Equal(string.Join("\n", expected), string.Join("\n", actual));
    }

    [Fact]
    public async Task All_samples_are_accepted()
    {
        var (folder, good, everything) = (TestDirectory.Create(), EInvoiceSamples.Authority(), EInvoiceSamples.Everything());
        var samples = new Dictionary<string, Invoice>
        {
            ["authority"] = good,
            ["credit"] = good with { Kind = InvoiceKind.CreditNote, PrecedingInvoices = [new("2026-100", new(2026, 12, 1))], Payment = new() { Terms = "Wir überweisen den Betrag." } },
            ["paid"] = good with { Prepaid = good.GetTotals().Gross },
            ["without-account"] = good with { Payment = new() { DueDate = new(2027, 1, 27) } },
            ["own-terms"] = good with { Payment = good.Payment! with { EarlyPayments = [], Terms = "Zahlbar sofort.\r\n#SKONTO#TAGE=7#PROZENT=3.00#BASISBETRAG=100.00#\r\n" } },
            ["own-words-and-discount"] = good with { Payment = good.Payment with { Terms = "Bitte pünktlich." } },
            ["dutch"] = good with { Culture = "nl-NL" },
            ["copy"] = good with { Kind = InvoiceKind.CreditNote, PrecedingInvoices = [new(good.Number)], Payment = good.Payment with { Terms = "Wir überweisen den Betrag." } },
            ["outside-vat"] = good with { Seller = good.Seller with { VatId = null, TaxNumber = "22/815/08154", Number = "L-1" }, Lines = [new("Mitgliedsbeitrag", 1, Unit.Piece, 50, Vat.OutsideScope("Nicht steuerbar"))] },
            ["everything"] = everything with { PrecedingInvoices = [everything.PrecedingInvoices[0]] },
            ["debit"] = good with { Payment = EInvoiceSamples.DirectDebit().Payment },
            ["card"] = good with { Payment = EInvoiceSamples.Card().Payment },
            ["paid-by-card"] = good with { Payment = EInvoiceSamples.PaidByCard().Payment, Prepaid = good.GetTotals().Gross },
        };
        foreach (var (name, invoice) in samples) invoice.SaveXRechnung(Path.Combine(folder, name + ".xml"));

        var results = await Kosit.ValidateAsync(folder, Cancellation);

        Assert.Equal(samples.Count, results.Count);
        var problems = results.Where(r => !r.IsAccepted || r.Codes.Except(Kosit.KnownRemarks).Any()).Select(r => $"{r.File}: {string.Join("\n  ", r.Messages)}");
        Assert.True(!problems.Any(), string.Join("\n", problems));
    }

    /// <summary>We refuse them for every invoice, so they have a code of our own (FOL130).</summary>
    [Fact]
    public async Task Two_ways_of_paying_are_refused_there_as_well()
    {
        var (folder, good) = (TestDirectory.Create(), EInvoiceSamples.Authority());
        const string iban = "DE89370400440532013000";
        File.WriteAllBytes(Path.Combine(folder, "debit.xml"), CiiWriter.Write(good with { Payment = EInvoiceSamples.DirectDebit().Payment! with { Iban = iban } }, InvoiceFormat.XRechnung));
        File.WriteAllBytes(Path.Combine(folder, "card.xml"), CiiWriter.Write(good with { Payment = EInvoiceSamples.Card().Payment! with { Iban = iban } }, InvoiceFormat.XRechnung));

        var results = (await Kosit.ValidateAsync(folder, Cancellation)).ToDictionary(r => r.File);

        Assert.Equal((false, "BR-DE-25-b"), (results["debit.xml"].IsAccepted, Assert.Single(results["debit.xml"].Codes.Except(Kosit.KnownRemarks))));
        Assert.Equal((false, "BR-DE-24-b"), (results["card.xml"].IsAccepted, Assert.Single(results["card.xml"].Codes.Except(Kosit.KnownRemarks))));
    }

    /// <summary>This proves that our codes are the official ones, and that each mistake really is one.</summary>
    [Fact]
    public async Task The_validator_sees_the_same_mistakes()
    {
        var folder = TestDirectory.Create();
        var cases = BrokenInvoices.XRechnung.Where(b => b.Official is not null).Index().ToDictionary(c => $"{c.Index}.xml", c => c.Item);
        foreach (var (name, broken) in cases) File.WriteAllBytes(Path.Combine(folder, name), CiiWriter.Write(broken.Invoice, InvoiceFormat.XRechnung));

        var results = (await Kosit.ValidateAsync(folder, Cancellation)).ToDictionary(r => r.File);

        // Errors in the schema have codes that start with "cvc".
        var wrong = cases.Where(c => results[c.Key] is var r && (r.IsAccepted || !r.Codes.Any(code => c.Value.Official == BrokenInvoice.Schema ? code.StartsWith("cvc", StringComparison.Ordinal) : code == c.Value.Official)))
            .Select(c => $"{c.Value.Code} {c.Value.Name}: the validator reports {string.Join("\n    ", results[c.Key].Messages)}");
        Assert.True(!wrong.Any(), string.Join("\n", wrong));
    }
}
