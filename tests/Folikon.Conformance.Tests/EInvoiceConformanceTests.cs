using Folikon.EInvoice;
using Folikon.Samples;

namespace Folikon.Conformance.Tests;

/// <summary>Checks invoices with Mustang, which contains the official rules of Factur-X 1.10.</summary>
public class EInvoiceConformanceTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static readonly Dictionary<string, Func<Invoice>> Samples = new()
    {
        ["de"] = EInvoiceSamples.German,
        ["fr"] = () => EInvoiceSamples.French(),
        ["en"] = EInvoiceSamples.EnglishCreditNote,
        ["everything"] = EInvoiceSamples.Everything,
    };

    [Fact]
    public async Task French_invoices_follow_the_official_French_rules()
    {
        var folder = TestDirectory.Create();
        File.WriteAllBytes(Path.Combine(folder, "sample.xml"), EInvoiceSamples.French().ToXml());
        for (var seed = 0; seed < 45; seed++) File.WriteAllBytes(Path.Combine(folder, $"random-{seed}.xml"), RandomInvoice.CreateFrench(seed).ToXml());
        for (var seed = 0; seed < 20; seed++)
        {
            // Every third one is an invoice that is not paid yet.
            var collected = RandomInvoice.Collected(RandomInvoice.CreateFrench(3 * seed), seed);
            if (collected.Prepaid != 0) collected = collected with { France = collected.France! with { PaidOn = collected.Date } };
            File.WriteAllBytes(Path.Combine(folder, $"collected-{seed}.xml"), collected.ToXml());
        }
        // The same mistakes that our checks find, written without them.
        var mistakes = BrokenInvoices.French.Where(b => b.Official is not null).Index().ToDictionary(c => $"mistake-{c.Index}.xml", c => c.Item);
        foreach (var (name, broken) in mistakes) File.WriteAllBytes(Path.Combine(folder, name), Folikon.EInvoice.Xml.CiiWriter.Write(broken.Invoice));

        var errors = await Mustang.FindFrenchErrorsAsync(folder, Cancellation);

        var wrong = errors.Where(e => !mistakes.ContainsKey(e.Key) && e.Value.Count > 0).Select(e => $"{e.Key}: {string.Join("\n    ", e.Value)}");
        Assert.True(!wrong.Any(), string.Join("\n", wrong));
        var missed = mistakes.Where(m => !errors[m.Key].Any(e => e.StartsWith(m.Value.Official + "_", StringComparison.Ordinal) || e.StartsWith(m.Value.Official + "-", StringComparison.Ordinal))).Select(m => $"{m.Value.Code} {m.Value.Name}: the official rules report {string.Join("\n    ", errors[m.Key])}");
        Assert.True(!missed.Any(), string.Join("\n", missed));
    }

    [Fact]
    public async Task All_samples_pass_Mustang()
    {
        var folder = TestDirectory.Create();
        foreach (var (name, create) in Samples) create().SavePdf(Path.Combine(folder, name + ".pdf"), new InvoiceDesign { Logo = ImageSource.FromFile(Path.Combine(AppContext.BaseDirectory, "sample-logo.png")) });
        var invoice = EInvoiceSamples.German();
        Pdf.Create(doc =>
        {
            doc.Title("Own layout").Culture(invoice.Culture).AttachInvoice(invoice);
            doc.Heading(invoice.Number);
        }).Save(Path.Combine(folder, "own.pdf"));

        var (mustang, vera) = (Mustang.ValidateAsync(folder, Cancellation), VeraPdf.ValidateAsync(Directory.GetFiles(folder, "*.pdf"), Cancellation));
        var results = await mustang;

        Assert.All(results, r => Assert.True(r.IsValid && r.Errors.Count == 0, $"{r.File}: {string.Join("\n", r.Errors)}"));
        // These two have a period instead of a delivery date. Leaving the empty element out would be worse, see CiiWriter.
        Assert.Equal(["en.pdf", "fr.pdf"], results.Where(r => r.Warnings.Count > 0).Select(r => r.File).Order(StringComparer.Ordinal));
        Assert.All(results.SelectMany(r => r.Warnings), w => Assert.Contains("PEPPOL-EN16931-R008", w));
        Assert.All(await vera, r => Assert.True(r.Compliant, $"{r.File} fails {r.Flavour}:\n{r.Details}"));
    }

    [Fact]
    public async Task Direct_debits_and_cards_pass_Mustang()
    {
        var folder = TestDirectory.Create();
        foreach (var (name, invoice) in new[] { ("debit", EInvoiceSamples.DirectDebit()), ("card", EInvoiceSamples.Card()), ("paid", EInvoiceSamples.PaidByCard()) }) invoice.SavePdf(Path.Combine(folder, name + ".pdf"));
        for (var seed = 0; seed < 45; seed++)
        {
            // Mustang calculates with two decimals, which yen do not have.
            var random = RandomInvoice.Create(seed);
            File.WriteAllBytes(Path.Combine(folder, $"{seed}.xml"), RandomInvoice.Collected(random with { Currency = random.Currency == "JPY" ? "EUR" : random.Currency }, seed).ToXml());
        }

        var (mustang, vera) = (Mustang.ValidateAsync(folder, Cancellation), VeraPdf.ValidateAsync(Directory.GetFiles(folder, "*.pdf"), Cancellation));
        var results = await mustang;

        Assert.Equal(48, results.Count(r => r.IsValid));
        var problems = results.Where(r => r.Errors.Count + r.Warnings.Count > 0).Select(r => $"{r.File}: {string.Join("\n    ", r.Errors.Concat(r.Warnings))}");
        Assert.True(!problems.Any(), string.Join("\n", problems));
        Assert.All(await vera, r => Assert.True(r.Compliant, $"{r.File} fails {r.Flavour}:\n{r.Details}"));
    }

    /// <summary>
    /// Two rules of the European standard report several documents as a mistake of one, which its authors know:
    /// https://github.com/ConnectingEurope/eInvoicing-EN16931/issues/508. Mustang only warns about it.
    /// </summary>
    [Fact]
    public async Task Supporting_documents_pass_Mustang()
    {
        var folder = TestDirectory.Create();
        var sheet = Pdf.Create(doc => doc.Title("Stundenzettel").Culture("de-DE").Paragraph("4,5 Stunden")).ToArray();
        (EInvoiceSamples.German() with { SupportingDocuments = [new("Stundenzettel März.pdf", sheet, "Montage"), new("Foto.png", File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "sample-logo.png")))] }).SavePdf(Path.Combine(folder, "documents.pdf"));

        var (mustang, vera) = (Mustang.ValidateAsync(folder, Cancellation), VeraPdf.ValidateAsync(Directory.GetFiles(folder), Cancellation));

        var result = Assert.Single(await mustang);
        Assert.True(result.IsValid && result.Errors.Count == 0, string.Join("\n", result.Errors));
        Assert.All(result.Warnings, w => Assert.Matches("CII-SR-47[56]", w));
        Assert.All(await vera, r => Assert.True(r.Compliant, $"{r.File} fails {r.Flavour}:\n{r.Details}"));
    }
}
