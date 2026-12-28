using static Folikon.Tests.DocumentTests;

namespace Folikon.Tests;

public sealed class SavingTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("folikon").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static PdfDocument Good => Pdf.Create(doc => Start(doc).Table(Enumerable.Range(0, 500), t => t.Column("Number", x => x)));

    [Fact]
    public async Task All_ways_to_save_give_the_same_file()
    {
        var expected = Good.ToArray();
        var ct = TestContext.Current.CancellationToken;

        Good.Save(Path.Combine(_folder, "a.pdf"));
        await Good.SaveAsync(Path.Combine(_folder, "b.pdf"), ct);
        var (stream, asyncStream) = (new MemoryStream(), new MemoryStream());
        Good.Save(stream);
        await Good.SaveAsync(asyncStream, ct);

        Assert.All([File.ReadAllBytes(Path.Combine(_folder, "a.pdf")), File.ReadAllBytes(Path.Combine(_folder, "b.pdf")), stream.ToArray(), asyncStream.ToArray()], b => Assert.Equal(expected, b));
    }

    /// <summary>Fonts and their rules are shared by all threads, and each of them remembers what it has looked up.</summary>
    [Fact]
    public void A_document_can_be_saved_by_several_threads()
    {
        var fonts = FontFamily.FromBytes(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fonts", "SourceSans3-Regular.otf")));
        var document = Pdf.Create(doc =>
        {
            Start(doc).Theme(new Theme { Fallbacks = [fonts] }).Footer(f => f.PageNumbers("{0}/{1}"));
            doc.Paragraph("fi ffl Übergröße Ελλάδα България e\u0301 m\u0303 Tel. +49 221 555-01");
            doc.Table(Enumerable.Range(0, 200), t => { t.Column("Text", x => $"Größe {x} für Köln"); t.Column("Zahl", x => x * 1.5m).AsMoney("EUR"); });
        });
        var results = new byte[40][];
        Parallel.For(0, results.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i => results[i] = document.ToArray());
        Assert.All(results, r => Assert.Equal(results[0], r));
        Assert.Equal(document.ToArray(), results[0]);
    }

    [Fact]
    public async Task A_failed_save_leaves_the_old_file_alone()
    {
        var path = Path.Combine(_folder, "invoice.pdf");
        File.WriteAllText(path, "old");
        // Each value is asked for twice: for the column width, and when its page is made. By then, other pages have been written.
        var calls = 0;
        var bad = Pdf.Create(doc => Start(doc).Table(Enumerable.Range(0, 500), t => t.Column("Number", x => x == 400 && ++calls % 2 == 0 ? throw new InvalidOperationException("no data") : x)));

        Assert.Throws<InvalidOperationException>(() => bad.Save(path));
        await Assert.ThrowsAsync<InvalidOperationException>(() => bad.SaveAsync(path, TestContext.Current.CancellationToken));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Good.SaveAsync(path, new CancellationToken(canceled: true)));

        Assert.Equal("old", File.ReadAllText(path));
        Assert.Equal([path], Directory.GetFiles(_folder));

        Good.Save(path);
        Assert.Equal(Good.ToArray(), File.ReadAllBytes(path));
        Assert.Equal([path], Directory.GetFiles(_folder));
    }

    [Fact]
    public async Task A_missing_folder_is_named()
    {
        var folder = Path.Combine(_folder, "missing");
        var path = Path.Combine(folder, "a.pdf");
        Exception[] errors = [Assert.Throws<DirectoryNotFoundException>(() => Good.Save(path)),
            await Assert.ThrowsAsync<DirectoryNotFoundException>(() => Good.SaveAsync(path, TestContext.Current.CancellationToken))];
        Assert.All(errors, e =>
        {
            Assert.Contains($"'{folder}'", e.Message);
            Assert.DoesNotContain(".tmp", e.Message);
        });
    }

    /// <summary>Someone who closes the page should not cost any more time, also before the first page is sent.</summary>
    [Theory, InlineData(100, "measuring"), InlineData(6000, "counting"), InlineData(16_000, "drawing")]
    public async Task Cancelling_works_at_any_time(int after, string during)
    {
        const int rows = 5000;
        using var cancellation = new CancellationTokenSource();
        var calls = 0;
        var document = Pdf.Create(doc =>
        {
            doc.Title("Long").Culture("en-GB").TableOfContents();
            doc.Heading("Rows");
            doc.Table(Enumerable.Range(0, rows), t => t.Column("Number", x =>
            {
                if (++calls == after) cancellation.Cancel();
                return x;
            }));
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => document.SaveAsync(Stream.Null, cancellation.Token));
        Assert.True(calls < after + 200, $"While {during}, {calls - after} more rows were read.");
    }

    [Fact]
    public void The_same_document_can_be_saved_by_many_threads()
    {
        var document = Good;
        var expected = document.ToArray();
        var results = new byte[8][];

        Parallel.For(0, results.Length, i => results[i] = document.ToArray());

        Assert.All(results, r => Assert.Equal(expected, r));
    }
}
