using System.Collections.Concurrent;
using Folikon.Core.Documents;
using Folikon.Core.Tests;
using Folikon.Core.Text;
using Folikon.Layout.Blocks;
using Folikon.Layout.Pages;
using Folikon.Layout.Text;
using Folikon.Tests.Shared;
using UglyToad.PdfPig.Tokens;
using static Folikon.Layout.Tests.LayoutTest;

namespace Folikon.Layout.Tests.Paging;

public class HeadingPagesTests
{
    /// <summary>Headings can be in tables, columns, boxes and lists, whose blocks are placed several times while a page is laid out.</summary>
    [Fact]
    public void The_counting_pass_finds_the_page_of_every_heading()
    {
        var problems = new ConcurrentBag<string>();
        var (documents, headings) = (0, 0);
        Parallel.For(1, 61, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = TestContext.Current.CancellationToken }, seed =>
        {
            RandomDocument First() => new(seed);
            var (counted, drawn) = (First(), First());
            List<int?> found;
            var stream = new MemoryStream();
            try
            {
                var (template, body) = (counted.Page(), new StackBlock(counted.Blocks(12, depth: 0)));
                var context = Context(counted.Headings);
                new DocumentLayout(body, template, context).CountPages();
                found = [.. counted.Headings.Select(context.PageOf)];

                (template, body) = (drawn.Page(), new StackBlock(drawn.Blocks(12, depth: 0)));
                new DocumentLayout(body, template, Context(drawn.Headings)).Write(new DocumentWriter(stream, SampleDocuments.Properties("Random", "en")));
            }
            catch (DocumentException) { return; }

            using var pdf = new PdfInspector(stream.ToArray());
            var expected = HeadingPages(pdf);
            Interlocked.Increment(ref documents);
            Interlocked.Add(ref headings, expected.Count);
            if (!expected.SequenceEqual(found.Select(p => p ?? 0))) problems.Add($"Seed {seed}: found {string.Join(" ", found)}, but they are on {string.Join(" ", expected)}.");
        });

        Assert.True(problems.IsEmpty, string.Join("\n", problems.Take(5)));
        Assert.True(documents >= 45 && headings >= 100, $"Only {headings} headings in {documents} documents.");
    }

    [Fact]
    public void A_heading_that_moves_to_the_next_page_counts_there()
    {
        // 160 points are 11 lines.
        Block Lines(int count) => new StackBlock([.. Enumerable.Range(0, count).Select(i => Paragraph($"{i}"))]);

        // At the end of a page, it moves with the text below it.
        Assert.Equal([1, 2], Pages(h => [h("a"), Lines(9), h("b"), Lines(1)]));
        Assert.Equal([1, 1], Pages(h => [h("a"), Lines(8), h("b"), Lines(1)]));
        // Together with others, it is first placed on one page and then on the next.
        Assert.Equal([1, 2], Pages(h => [h("a"), Lines(5), new KeepTogetherBlock(new StackBlock([h("b"), Lines(6)]))]));
        // Empty headings are nowhere.
        Assert.Equal([1, null, 1], Pages(h => [h("a"), h(""), h("b"), Lines(1)]));

        static List<int?> Pages(Func<Func<string, Block>, Block[]> content)
        {
            var headings = new List<Anchor>();
            var blocks = content(text =>
            {
                headings.Add(new(null, text, 1));
                return new ParagraphBlock([new TextInline(text, Style)], HorizontalAlignment.Left, headingLevel: 1) { Anchor = headings[^1] };
            });
            var context = Context(headings);
            new DocumentLayout(new StackBlock(blocks), new(300, 200, new(20), null, null, null, 10), context).CountPages();
            return [.. headings.Select(context.PageOf)];
        }
    }

    /// <summary>Finding headings must not make long documents without contents slower.</summary>
    [Fact]
    public void Documents_without_contents_are_still_laid_out_once()
    {
        var counting = new Counting();
        var anchor = new Anchor("a", "Heading", 1);
        var heading = new ParagraphBlock([new TextInline("Heading", Style)], HorizontalAlignment.Left, headingLevel: 1) { Anchor = anchor };
        var layout = new DocumentLayout(new StackBlock([heading, counting, new PageBreakBlock(), Paragraph("b")]), new(300, 200, new(20), null, null, Paragraph("Footer"), 10), Context([anchor]));
        layout.Write(new DocumentWriter(new MemoryStream(), SampleDocuments.Properties("Once", "en")));
        Assert.Equal(1, counting.Count);
    }

    private static LayoutContext Context(IReadOnlyList<Anchor> headings) => new([], MissingCharacterPolicy.Fail, _ => { }) { Headings = headings };

    /// <summary>The page of each heading, from the structure of the file.</summary>
    private static List<int> HeadingPages(PdfInspector pdf)
    {
        var pages = pdf.Get<ArrayToken>(pdf.Catalog, "Pages/Kids").Data.Select(p => ((IndirectReferenceToken)p).Data).ToList();
        var result = new List<int>();
        Read(pdf.Get(pdf.Catalog, "StructTreeRoot/K"));
        return result;

        void Read(IToken token)
        {
            if (pdf.Resolve(token) is not DictionaryToken element || !element.Data.TryGetValue("K", out var children)) return;
            if (element.Data.TryGetValue("S", out var name) && ((NameToken)name).Data == "H1") result.Add(pages.IndexOf(((IndirectReferenceToken)element.Data["Pg"]).Data) + 1);
            foreach (var child in ((ArrayToken)pdf.Resolve(children)).Data) Read(child);
        }
    }

    private sealed class Counting : Block
    {
        public int Count { get; private set; }
        public override string Description => "counting";
        public override WidthNeeds MeasureWidth(LayoutContext context) => default;

        public override Placement Place(Space space, LayoutContext context)
        {
            Count++;
            return new(new EmptyFragment(10), null);
        }
    }
}
