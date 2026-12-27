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
    public async Task The_French_sample_passes_the_official_French_rules()
    {
        var folder = TestDirectory.Create();
        var good = EInvoiceSamples.French();
        File.WriteAllBytes(Path.Combine(folder, "good.xml"), good.ToXml());
        // The rules must be able to fail: without details, they miss the notes and the code.
        File.WriteAllBytes(Path.Combine(folder, "bad.xml"), (good with { France = null }).ToXml());

        var (errors, wanted) = (Mustang.FindFrenchErrorsAsync(folder, "good.xml", Cancellation), Mustang.FindFrenchErrorsAsync(folder, "bad.xml", Cancellation));

        Assert.Empty(await errors);
        Assert.Equal(["BR-FR-05_BT-22_AAB", "BR-FR-05_BT-22_PMD", "BR-FR-05_BT-22_PMT", "BR-FR-08_BT-23"], (await wanted).Select(e => e.Split(':')[0]).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task All_samples_pass_Mustang()
    {
        var folder = TestDirectory.Create();
        foreach (var (name, create) in Samples)
        {
            var invoice = create();
            Pdf.Create(doc =>
            {
                doc.Title($"Own layout {name}").Culture(invoice.Culture).Created(new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero)).AttachInvoice(invoice);
                doc.Heading(invoice.Number);
            }).Save(Path.Combine(folder, name + ".pdf"));
        }

        var (mustang, vera) = (Mustang.ValidateAsync(folder, Cancellation), VeraPdf.ValidateAsync(Directory.GetFiles(folder, "*.pdf"), Cancellation));
        var results = await mustang;

        Assert.All(results, r => Assert.True(r.IsValid && r.Errors.Count == 0, $"{r.File}: {string.Join("\n", r.Errors)}"));
        // These two have a period instead of a delivery date. Leaving the empty element out would be worse, see CiiWriter.
        Assert.Equal(["en.pdf", "fr.pdf"], results.Where(r => r.Warnings.Count > 0).Select(r => r.File).Order(StringComparer.Ordinal));
        Assert.All(results.SelectMany(r => r.Warnings), w => Assert.Contains("PEPPOL-EN16931-R008", w));
        Assert.All(await vera, r => Assert.True(r.Compliant, $"{r.File} fails {r.Flavour}:\n{r.Details}"));
    }
}
