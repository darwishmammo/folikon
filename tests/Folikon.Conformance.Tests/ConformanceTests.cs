using Folikon.Tests.Shared;

namespace Folikon.Conformance.Tests;

public class ConformanceTests
{
    [Fact]
    public async Task All_documents_pass_both_standards()
    {
        var documents = SampleDocuments.All.Concat(AwkwardDocuments.All).ToList();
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
