using System.Collections.Concurrent;
using System.Diagnostics;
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
            var generator = new Generator(seed);
            var template = generator.Page();
            var body = new StackBlock(generator.Blocks(12, depth: 0));
            var stream = new MemoryStream();
            try
            {
                new DocumentLayout(body, template, LayoutTest.Context()).Write(new DocumentWriter(stream, SampleDocuments.Properties("Random", "en")));
            }
            catch (DocumentException e) when (e.Message.Contains("no room", StringComparison.Ordinal))
            {
                // Very narrow pages cannot show a table with several columns, and say so.
                Interlocked.Increment(ref refused);
                return;
            }
            using var pdf = new PdfInspector(stream.ToArray());
            Interlocked.Add(ref pages, pdf.Pdf.NumberOfPages);
            if (Check(pdf, generator.Words, template) is { } problem) problems.Add($"Seed {seed}: {problem}");
        });

        Assert.True(problems.IsEmpty, string.Join("\n", problems.Take(5)));
        Assert.InRange(refused, 0, documents / 5);
        Assert.True(pages > 3 * documents, $"Only {pages} pages are too few to say much about page breaks.");
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(60), $"Took {clock.Elapsed}.");
    }

    private static string? Check(PdfInspector pdf, string expected, PageTemplate template)
    {
        var contents = new Dictionary<(int Page, int Id), string>();
        foreach (var page in pdf.Pdf.GetPages())
        {
            foreach (var content in page.GetMarkedContents().Where(c => c.MarkedContentIdentifier >= 0))
                contents.Add((page.Number - 1, content.MarkedContentIdentifier), string.Concat(content.Letters.Select(l => l.Value)));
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

    private static bool IsInside(Letter letter, PageTemplate template)
    {
        const double tolerance = 0.01;
        return letter.StartBaseLine.X >= template.Margins.Left - tolerance && letter.EndBaseLine.X <= template.Width - template.Margins.Right + tolerance
            && letter.StartBaseLine.Y >= template.Margins.Bottom && letter.StartBaseLine.Y <= template.Height - template.Margins.Top;
    }

    private sealed class Generator(int seed)
    {
        private readonly Random _random = new(seed);
        private readonly StringBuilder _words = new();
        private int _count;

        /// <summary>All words so far, without spaces.</summary>
        public string Words => _words.ToString();

        public PageTemplate Page()
        {
            var footer = new ParagraphBlock([new PageNumberInline(LayoutTest.Style), new TextInline("/", LayoutTest.Style), new PageCountInline(LayoutTest.Style)], HorizontalAlignment.Right);
            return new(_random.Next(100, 596), _random.Next(100, 843), new(_random.Next(5, 15)), null, null, _random.Next(2) == 0 ? footer : null, 5);
        }

        public List<Block> Blocks(int most, int depth) => [.. Enumerable.Range(0, _random.Next(1, most + 1)).Select(_ => Next(depth))];

        private Block Next(int depth) => _random.Next(depth > 2 ? 3 : 9) switch
        {
            0 => Text(_random.Next(1, 5), keepsWithNext: true),
            1 => new StackBlock([Text(_random.Next(0, 3)), new SpacerBlock(_random.Next(30))]),
            2 or 3 => Text(_random.Next(1, 60)),
            4 => new BoxBlock(new StackBlock(Blocks(3, depth + 1)), new() { Padding = new(_random.Next(6)), BorderWidth = _random.Next(2) }),
            5 => new KeepTogetherBlock(new StackBlock(Blocks(3, depth + 1))),
            6 when depth == 0 => new PageBreakBlock(),
            6 or 7 => new RowBlock([.. Enumerable.Range(0, _random.Next(1, 3)).Select(_ =>
                new RowItem(_random.Next(2) == 0 ? new ColumnWidth.Share(_random.Next(1, 4)) : new ColumnWidth.Content(), new StackBlock(Blocks(3, depth + 1))))], _random.Next(8)),
            _ => Table(depth),
        };

        private TableBlock Table(int depth)
        {
            var columns = _random.Next(1, 4);
            // The words must be made in reading order: header, rows, totals.
            TableRow Row(HeaderScope? header, int words) => new([.. Enumerable.Range(0, columns).Select(_ => new TableCell(Text(_random.Next(0, words)), Header: header))]);
            var top = Row(HeaderScope.Column, 3);
            var rows = new List<TableRow>();
            for (var i = _random.Next(0, 15); i > 0; i--)
            {
                if (columns > 1 && _random.Next(4) == 0)
                {
                    rows.Add(new([new(Text(_random.Next(8)), RowSpan: 2), .. Enumerable.Range(1, columns - 1).Select(_ => new TableCell(Text(_random.Next(5))))]));
                    rows.Add(new([new(new StackBlock(Blocks(2, depth + 1)), ColumnSpan: columns - 1)]));
                }
                else rows.Add(Row(null, _random.Next(6) == 0 ? 80 : 6));
            }
            return new([.. Enumerable.Range(0, columns).Select(_ => _random.Next(2) == 0 ? (ColumnWidth)new ColumnWidth.Content() : new ColumnWidth.Share(1))],
                [top], new RowList(rows), _random.Next(2) == 0 ? [Row(null, 4)] : [], new TableStyle { CellPadding = new(_random.Next(3)), RowLine = 0.5 }) { SpaceBefore = 3, SpaceAfter = 3 };
        }

        private ParagraphBlock Text(int words, bool keepsWithNext = false)
        {
            var text = string.Join(" ", Enumerable.Range(0, words).Select(_ => Word()));
            return new([new TextInline(text, LayoutTest.Style with { Size = _random.Next(6, 13) })], (HorizontalAlignment)_random.Next(3)) { KeepsWithNext = keepsWithNext, SpaceAfter = _random.Next(6) };
        }

        /// <summary>Words such as "xbca", which contain no ligature and no place where a line could end.</summary>
        private string Word()
        {
            const string letters = "abcdeghkmnopqrsuvwyz";
            var word = "x";
            for (var rest = ++_count; rest > 0; rest /= letters.Length) word += letters[rest % letters.Length];
            _words.Append(word);
            return word;
        }
    }
}
