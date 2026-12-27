using System.Text;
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
        var results = await Mustang.ValidateAsync(Samples.Select(s => Write(folder, s.Key, s.Value().ToXml())), Cancellation);

        Assert.All(results, r => Assert.True(r.IsValid && r.Errors.Count == 0, $"{r.File}: {string.Join("\n", r.Errors)}"));
        // These two have a period instead of a delivery date. Leaving the empty element out would be worse, see CiiWriter.
        Assert.Equal(["fr.xml", "en.xml"], results.Where(r => r.Warnings.Count > 0).Select(r => Path.GetFileName(r.File)));
        Assert.All(results.SelectMany(r => r.Warnings), w => Assert.Contains("PEPPOL-EN16931-R008", w));
    }

    /// <summary>Without this, a broken test setup would look like success.</summary>
    [Fact]
    public async Task Mustang_finds_a_mistake()
    {
        var xml = Encoding.UTF8.GetString(EInvoiceSamples.German().ToXml());
        var wrong = xml.Replace("<ram:GrandTotalAmount>1360.62<", "<ram:GrandTotalAmount>1360.63<", StringComparison.Ordinal);
        Assert.NotEqual(xml, wrong);
        var folder = TestDirectory.Create();
        var path = Write(folder, "wrong", Encoding.UTF8.GetBytes(wrong));

        var (single, all) = (Mustang.ValidateAsync([path], Cancellation), Mustang.AreAllValidAsync(folder, Cancellation));

        var result = Assert.Single(await single);
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("BR-CO-15", StringComparison.Ordinal));
        Assert.False(await all);
    }

    private static string Write(string folder, string name, byte[] content)
    {
        var path = Path.Combine(folder, name + (content[0] == '%' ? ".pdf" : ".xml"));
        File.WriteAllBytes(path, content);
        return path;
    }
}
