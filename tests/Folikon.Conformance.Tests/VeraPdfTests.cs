namespace Folikon.Conformance.Tests;

public class VeraPdfTests
{
    [Fact]
    public async Task Reports_a_plain_pdf_as_not_compliant()
    {
        var path = MinimalPdf.Write(TestDirectory.Create());

        var results = await VeraPdf.ValidateAsync([path], TestContext.Current.CancellationToken);

        Assert.Equal(["3a", "ua1"], results.Select(r => r.Flavour).Order());
        Assert.All(results, r =>
        {
            Assert.Equal(path, r.File);
            Assert.False(r.Compliant);
            Assert.NotEmpty(r.Details);
        });
    }

    [Fact]
    public async Task Reports_an_unreadable_file_as_not_compliant()
    {
        var path = Path.Combine(TestDirectory.Create(), "broken.pdf");
        await File.WriteAllTextAsync(path, "not a pdf", TestContext.Current.CancellationToken);

        var results = await VeraPdf.ValidateAsync([path], TestContext.Current.CancellationToken);

        Assert.Equal(2, results.Count);
        Assert.All(results, r =>
        {
            Assert.False(r.Compliant);
            Assert.NotEmpty(r.Details);
        });
    }
}
