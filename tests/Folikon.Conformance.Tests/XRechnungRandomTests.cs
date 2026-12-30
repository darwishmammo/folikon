using Folikon.Samples;

namespace Folikon.Conformance.Tests;

/// <summary>In a class of its own, so that it runs at the same time as the others.</summary>
public class XRechnungRandomTests
{
    [Fact]
    public async Task Random_invoices_are_accepted()
    {
        var folder = TestDirectory.Create();
        for (var seed = 0; seed < 200; seed++) RandomInvoice.CreateXRechnung(seed).SaveXRechnung(Path.Combine(folder, $"{seed}.xml"));
        for (var seed = 200; seed < 260; seed++) RandomInvoice.Collected(RandomInvoice.CreateXRechnung(seed), seed).SaveXRechnung(Path.Combine(folder, $"{seed}-collected.xml"));

        var results = await Kosit.ValidateAsync(folder, TestContext.Current.CancellationToken);

        Assert.Equal(260, results.Count(r => r.IsAccepted));
        var problems = results.SelectMany(r => r.Codes.Except(Kosit.KnownRemarks).Select(code => (code, r.File))).ToLookup(p => p.code, p => p.File);
        Assert.True(problems.Count == 0, string.Join("\n", problems.Select(p => $"{p.Key}: {string.Join(", ", p)}")));
    }
}
