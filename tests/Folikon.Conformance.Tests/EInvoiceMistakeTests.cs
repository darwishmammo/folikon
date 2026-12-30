using System.Text;
using Folikon.EInvoice.Xml;
using Folikon.Samples;

namespace Folikon.Conformance.Tests;

public class EInvoiceMistakeTests
{
    [Fact]
    public async Task Mustang_accepts_random_invoices()
    {
        var folder = TestDirectory.Create();
        for (var seed = 0; seed < 60; seed++) File.WriteAllBytes(Path.Combine(folder, $"{seed}.xml"), RandomInvoice.Create(seed).ToXml());
        for (var seed = 60; seed < 70; seed++) RandomInvoice.Create(seed).SavePdf(Path.Combine(folder, $"{seed}.pdf"));

        var (mustang, vera) = (Mustang.ValidateAsync(folder, TestContext.Current.CancellationToken), VeraPdf.ValidateAsync(Directory.GetFiles(folder, "*.pdf"), TestContext.Current.CancellationToken));

        var results = await mustang;
        Assert.Equal(70, results.Count(r => r.IsValid));
        // Mustang calculates every invoice again, but always with two decimals. Yen have none.
        var problems = results.SelectMany(r => r.Errors.Concat(r.Warnings.Where(w => !(w.StartsWith("Arithmetical issue", StringComparison.Ordinal) && IsInYen(r.File)))).Select(text => (text, r.File))).ToLookup(p => p.text, p => p.File);
        Assert.Contains(results, r => IsInYen(r.File) && r.Warnings.Count > 0);
        Assert.True(problems.Count == 0, string.Join("\n\n", problems.Select(p => $"{string.Join(", ", p)}: {p.Key}")));
        Assert.All(await vera, r => Assert.True(r.Compliant, $"{r.File} fails {r.Flavour}:\n{r.Details}"));

        static bool IsInYen(string file) => RandomInvoice.Create(int.Parse(Path.GetFileNameWithoutExtension(file), System.Globalization.CultureInfo.InvariantCulture)).Currency == "JPY";
    }

    /// <summary>This proves that our codes are the official ones, that each mistake really is one, and that the tests would notice mistakes at all.</summary>
    [Fact]
    public async Task Mustang_sees_the_same_mistakes()
    {
        var folder = TestDirectory.Create();
        var cases = BrokenInvoices.All.Where(b => b.Official is not null).Index().ToDictionary(c => $"{c.Index}.xml", c => c.Item);
        foreach (var (name, broken) in cases) File.WriteAllBytes(Path.Combine(folder, name), CiiWriter.Write(broken.Invoice));
        // Folikon calculates the totals itself, so a wrong one has to be made by hand.
        var xml = Encoding.UTF8.GetString(EInvoiceSamples.German().ToXml());
        File.WriteAllText(Path.Combine(folder, "total.xml"), xml.Replace("<ram:GrandTotalAmount>1360.62<", "<ram:GrandTotalAmount>1360.63<", StringComparison.Ordinal));

        var results = (await Mustang.ValidateAsync(folder, TestContext.Current.CancellationToken)).ToDictionary(r => r.File);

        // The official files report a missing payment date (BR-CO-25) only as a warning, although the standard demands it.
        Assert.Equal(["BR-CO-25", "BR-CO-25", "BR-CO-25"], cases.Where(c => results[c.Key].IsValid).Select(c => c.Value.Code));
        Assert.False(results["total.xml"].IsValid);
        Assert.Contains(results["total.xml"].Errors, e => e.Contains("BR-CO-15", StringComparison.Ordinal));
        var wrong = cases.Where(c => !IsReported(c.Value.Official!, results[c.Key])).Select(c => $"{c.Value.Code} {c.Value.Name}: Mustang reports {string.Join("\n    ", results[c.Key].Errors.Concat(results[c.Key].Warnings))}");
        Assert.True(!wrong.Any(), string.Join("\n", wrong));

        static bool IsReported(string rule, MustangResult result) =>
            rule == BrokenInvoice.Schema ? result.BreaksSchema : result.Errors.Concat(result.Warnings).Any(e => e.Contains($"[{rule}]", StringComparison.Ordinal) || e.Contains($"ID {rule}]", StringComparison.Ordinal));
    }
}
