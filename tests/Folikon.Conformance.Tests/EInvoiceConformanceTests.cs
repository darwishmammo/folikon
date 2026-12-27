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
    public async Task All_samples_pass_Mustang()
    {
        var folder = TestDirectory.Create();
        foreach (var (name, create) in Samples) File.WriteAllBytes(Path.Combine(folder, name + ".xml"), create().ToXml());

        var results = await Mustang.ValidateAsync(folder, Cancellation);

        Assert.All(results, r => Assert.True(r.IsValid && r.Errors.Count == 0, $"{r.File}: {string.Join("\n", r.Errors)}"));
        // These two have a period instead of a delivery date. Leaving the empty element out would be worse, see CiiWriter.
        Assert.Equal(["en.xml", "fr.xml"], results.Where(r => r.Warnings.Count > 0).Select(r => r.File).Order());
        Assert.All(results.SelectMany(r => r.Warnings), w => Assert.Contains("PEPPOL-EN16931-R008", w));
    }
}
