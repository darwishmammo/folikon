using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Folikon.Core.Documents;
using Folikon.Core.Tests;
using Folikon.Layout.Blocks;
using Folikon.Layout.Columns;
using Folikon.Layout.Pages;
using Folikon.Layout.Text;
using Folikon.Tests.Shared;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Tokens;

namespace Folikon.Layout.Tests.Paging;

/// <summary>
/// Random documents in which every word is unique. Whatever the page size and nesting, each word must be
/// in the file exactly once, inside the margins, and in the original order for screen readers.
/// </summary>
public class NothingIsLostTests
{
    [Fact]
    public void Every_word_of_random_documents_is_there_once_in_the_right_order()
    {
        const int documents = 150;
        var clock = Stopwatch.StartNew();
        var problems = new ConcurrentBag<string>();
        var (refused, pages) = (0, 0);
        Parallel.For(1, documents + 1, new ParallelOptions { MaxDegreeOfParallelism = 6, CancellationToken = TestContext.Current.CancellationToken }, seed =>
        {
            var generator = new RandomDocument(seed);
            var sections = generator.Sections();
            var stream = new MemoryStream();
            try
            {
                new DocumentLayout(sections, LayoutTest.Context()).Write(new DocumentWriter(stream, SampleDocuments.Properties("Random", "en")));
            }
            catch (DocumentException e) when (e.Message.Contains("no room", StringComparison.Ordinal))
            {
                // Very narrow pages cannot show a table with several columns, and say so.
                Interlocked.Increment(ref refused);
                return;
            }
            catch (DocumentException e)
            {
                problems.Add($"Seed {seed} on {string.Join(", ", sections.Select(s => $"{s.Template.Width} x {s.Template.Height}"))}: {e.Message}");
                return;
            }
            using var pdf = new PdfInspector(stream.ToArray());
            Interlocked.Add(ref pages, pdf.Pdf.NumberOfPages);
            if (Check(pdf, generator.Words, [.. sections.Select(s => s.Template)]) is { } problem) problems.Add($"Seed {seed}: {problem}");
        });

        Assert.True(problems.IsEmpty, string.Join("\n", problems.Take(5)));
        Assert.InRange(refused, 0, documents / 5);
        Assert.True(pages > 3 * documents, $"Only {pages} pages are too few to say much about page breaks.");
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(60), $"Took {clock.Elapsed}.");
    }

    private static string? Check(PdfInspector pdf, string expected, List<PageTemplate> templates)
    {
        var contents = new Dictionary<(int Page, int Id), string>();
        foreach (var page in pdf.Pdf.GetPages())
        {
            var template = templates.Single(t => Math.Abs(t.Width - page.Width) < 0.01);
            foreach (var content in page.GetMarkedContents().Where(c => c.MarkedContentIdentifier >= 0))
                contents.Add((page.Number - 1, content.MarkedContentIdentifier), string.Concat(content.Letters.Select(l => l.Value)));
            // Backgrounds and lines count as much as text: an empty box could cover the footer.
            var drawing = PdfInspector.Text(pdf.Get<StreamToken>(pdf.Catalog, $"Pages/Kids/{page.Number - 1}/Contents"));
            foreach (var area in drawing.Split('\n').Where(l => l.EndsWith(" re", StringComparison.Ordinal)))
                if (!IsAreaInside([.. area.Split(' ')[..4].Select(n => double.Parse(n, CultureInfo.InvariantCulture))], template)) return $"The area '{area}' on page {page.Number} is outside of the margins of {template.Width} x {template.Height} with {template.Margins}.";
            foreach (var letter in page.Letters.Where(l => !string.IsNullOrWhiteSpace(l.Value)))
                if (!IsInside(letter, template)) return $"'{letter.Value}' on page {page.Number} is outside of the margins at {letter.StartBaseLine}.";
        }

        var text = new StringBuilder();
        var pages = pdf.Get<ArrayToken>(pdf.Catalog, "Pages/Kids").Data.Select(p => ((IndirectReferenceToken)p).Data).ToList();
        Read(pdf.Get(pdf.Catalog, "StructTreeRoot/K"));
        var actual = text.ToString().Replace(" ", "");
        if (actual == expected) return null;
        var place = actual.Zip(expected).TakeWhile(p => p.First == p.Second).Count();
        return $"{actual.Length} letters instead of {expected.Length}. After {place}, \"{Part(expected)}\" became \"{Part(actual)}\".";

        string Part(string all) => all[Math.Max(0, place - 10)..Math.Min(all.Length, place + 30)];

        void Read(IToken token)
        {
            var element = (DictionaryToken)pdf.Resolve(token);
            if (!element.Data.TryGetValue("K", out var children)) return;
            foreach (var child in ((ArrayToken)pdf.Resolve(children)).Data)
            {
                if (child is NumericToken id) text.Append(contents[(PageOf(element), id.Int)]);
                else if (pdf.Resolve(child) is DictionaryToken other && other.Data.ContainsKey("MCID")) text.Append(contents[(PageOf(other), (int)pdf.Number(other, "MCID"))]);
                else Read(child);
            }
        }

        int PageOf(DictionaryToken element) => pages.IndexOf(((IndirectReferenceToken)element.Data["Pg"]).Data);
    }

    private static bool IsAreaInside(double[] area, PageTemplate template)
    {
        const double tolerance = 0.01;
        return area[0] >= template.Margins.Left - tolerance && area[0] + area[2] <= template.Width - template.Margins.Right + tolerance
            && area[1] >= template.Margins.Bottom - tolerance && area[1] + area[3] <= template.Height - template.Margins.Top + tolerance;
    }

    private static bool IsInside(Letter letter, PageTemplate template)
    {
        const double tolerance = 0.01;
        return letter.StartBaseLine.X >= template.Margins.Left - tolerance && letter.EndBaseLine.X <= template.Width - template.Margins.Right + tolerance
            && letter.StartBaseLine.Y >= template.Margins.Bottom && letter.StartBaseLine.Y <= template.Height - template.Margins.Top;
    }

}
