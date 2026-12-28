using Folikon.Samples;
using Folikon.Samples.Guide;
using Folikon.Tests.Shared;

namespace Folikon.Conformance.Tests;

public class ConformanceTests
{
    [Fact]
    public async Task All_documents_pass_both_standards()
    {
        var samples = new Dictionary<string, Action<Stream>>
        {
            ["report"] = ReportSample.Create().Save,
            ["languages"] = LanguagesSample.Create().Save,
            ["invoice-de-5"] = InvoiceSample.German(5).Save,
            ["invoice-de-60"] = InvoiceSample.German(60).Save,
            ["invoice-fr-300"] = InvoiceSample.French(300).Save,
        };
        var guide = GuideSamples.All.ToDictionary(s => "guide-" + s.Key, s => (Action<Stream>)s.Value(TestDirectory.Create()).Save);
        var documents = SampleDocuments.All.Concat(AwkwardDocuments.All).Concat(samples).Concat(guide).Concat(AwkwardDocuments.Random(40)).ToList();
        Assert.True(documents.Count > 50, "Too few random documents could be laid out.");
        var folder = TestDirectory.Create();
        var paths = new List<string>();
        foreach (var (name, write) in documents)
        {
            paths.Add(Path.Combine(folder, name + ".pdf"));
            using var file = File.Create(paths[^1]);
            write(file);
        }

        var results = await VeraPdf.ValidateAsync(paths, TestContext.Current.CancellationToken);

        Assert.Equal(2 * documents.Count, results.Count);
        var failures = results.Where(r => !r.Compliant).Select(r => $"{Path.GetFileName(r.File)} fails {r.Flavour}:\n{r.Details}");
        Assert.True(!failures.Any(), string.Join("\n\n", failures));
    }
}
