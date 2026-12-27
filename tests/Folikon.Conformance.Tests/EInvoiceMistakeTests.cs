using System.Text;
using Folikon.EInvoice.Xml;
using Folikon.Samples;

namespace Folikon.Conformance.Tests;

public class EInvoiceMistakeTests
{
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
        Assert.Equal(["BR-CO-25", "BR-CO-25"], cases.Where(c => results[c.Key].IsValid).Select(c => c.Value.Code));
        Assert.False(results["total.xml"].IsValid);
        Assert.Contains(results["total.xml"].Errors, e => e.Contains("BR-CO-15", StringComparison.Ordinal));
        var wrong = cases.Where(c => !IsReported(c.Value.Official!, results[c.Key])).Select(c => $"{c.Value.Code} {c.Value.Name}: Mustang reports {string.Join("\n    ", results[c.Key].Errors.Concat(results[c.Key].Warnings))}");
        Assert.True(!wrong.Any(), string.Join("\n", wrong));

        static bool IsReported(string rule, MustangResult result) =>
            rule == BrokenInvoice.Schema ? result.BreaksSchema : result.Errors.Concat(result.Warnings).Any(e => e.Contains($"[{rule}]", StringComparison.Ordinal) || e.Contains($"ID {rule}]", StringComparison.Ordinal));
    }
}
