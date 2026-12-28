using System.Collections.Concurrent;
using System.Globalization;
using Folikon.Core.Documents;
using Folikon.Core.Tests;
using Folikon.Core.Text;
using Folikon.Layout.Blocks;
using Folikon.Layout.Pages;
using Folikon.Layout.Text;
using Folikon.Tests.Shared;
using UglyToad.PdfPig.Content;
using static Folikon.Layout.Tests.LayoutTest;

namespace Folikon.Layout.Tests.Paging;

public class ContentsTests
{
    private static readonly PageTemplate Page = new(300, 200, new(20), null, null, null, 10);

    [Fact]
    public void Entries_show_the_right_page()
    {
        var problems = new ConcurrentBag<string>();
        var (documents, entries) = (0, 0);
        Parallel.For(1, 41, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = TestContext.Current.CancellationToken }, seed =>
        {
            var random = new RandomDocument(seed);
            var template = random.Page();
            // Half of them do not start a new page after the contents, so that a longer table moves everything below it.
            Block[] end = seed % 2 == 0 ? [new PageBreakBlock()] : [];
            var body = new StackBlock([Contents(random.Headings), .. end, .. random.Blocks(12, depth: 0)]);
            if (random.Headings.Count == 0) return;
            PdfInspector pdf;
            try { pdf = Write(body, template, random.Headings); }
            catch (DocumentException e) when (e.Message.Contains("no room", StringComparison.Ordinal)) { return; }
            using (pdf)
            {
                if (Check(pdf) is { } problem) problems.Add($"Seed {seed}: {problem}");
                Interlocked.Increment(ref documents);
                Interlocked.Add(ref entries, random.Headings.Count);
            }
        });
        Assert.True(problems.IsEmpty, string.Join("\n", problems.Take(5)));
        Assert.True(documents >= 25 && entries >= 60, $"Only {entries} entries in {documents} documents.");
    }

    /// <summary>Review focus: the contents change the numbers that they show.</summary>
    [Fact]
    public void Contents_that_change_the_page_numbers_settle()
    {
        // They need several pages themselves.
        using var many = Create(70, i => $"Heading {i}", linesBelow: 3);
        Assert.Null(Check(many));
        Assert.True(Tag.Read(many).OfType("TOCI").Select(t => t.OfType("Link").Single().Page).Distinct().Count() >= 6);

        // Around 10 and 100 pages, the numbers get wider, and then the titles need another line.
        for (var headings = 6; headings <= 14; headings++)
        {
            using var pdf = Create(headings, i => "Donaudampf schiff fahrts gesell schafts kapitän und ko", linesBelow: 9);
            Assert.Null(Check(pdf));
        }
        using var hundred = Create(97, i => "Donaudampf schiff fahrts gesellschafts kapitän u ko", linesBelow: 10);
        Assert.True(hundred.Pdf.NumberOfPages > 100);
        Assert.Null(Check(hundred));
    }

    [Fact]
    public void The_number_of_pages_can_be_shown_as_well()
    {
        var footer = new ParagraphBlock([new PageNumberInline(Style), new TextInline("/", Style), new PageCountInline(Style)], HorizontalAlignment.Right);
        using var pdf = Create(20, i => $"Heading {i}", linesBelow: 9, Page with { Footer = footer });
        Assert.Null(Check(pdf));
        Assert.EndsWith($"1/{pdf.Pdf.NumberOfPages}", pdf.Pdf.GetPage(1).Text);
    }

    [Fact]
    public void Long_titles_wrap_before_the_page_number()
    {
        string[] titles = ["Kurz", string.Join(" ", Enumerable.Repeat("Lang", 20)), "Mittel lang", ""];
        // A title that ends just before the numbers.
        var width = 260 - 5 - Paragraph("00").MeasureWidth(Context()).Full;
        while (Paragraph(titles[3] + "i").MeasureWidth(Context()).Full < width - 4) titles[3] += "i";
        using var pdf = Create(4, i => titles[i], linesBelow: 1);
        Assert.Null(Check(pdf));

        var lines = pdf.Pdf.GetPage(1).Letters.GroupBy(l => Math.Round(l.StartBaseLine.Y, 1)).OrderByDescending(g => g.Key).Select(g => g.OrderBy(l => l.StartBaseLine.X).ToList()).ToList();
        string Text(int line) => string.Concat(lines[line].Select(l => l.Value));
        Assert.StartsWith("Kurz", Text(0), StringComparison.Ordinal);
        Assert.EndsWith("1", Text(0), StringComparison.Ordinal);
        // The long title has several lines, and only the last one has dots and a number.
        var last = lines.FindIndex(l => l[0].Value == "M") - 1;
        Assert.True(last >= 2);
        Assert.All(Enumerable.Range(1, last - 1), i => Assert.DoesNotMatch(@"[.\d]", Text(i)));
        Assert.Matches(@"Lang(\s*\.)+\s*\d$", Text(last));

        // All numbers end at the right edge, and the dots stand below each other.
        var numbered = new[] { 0, last, last + 1 }.Select(i => lines[i]).ToList();
        Assert.All(numbered, l => Assert.Equal(280, l[^1].EndBaseLine.X, 0.05));
        var dots = numbered.Select(l => l.Where(x => x.Value == ".").Select(x => Math.Round(x.StartBaseLine.X, 1)).ToList()).ToList();
        Assert.All(dots, d => Assert.True(d.Count > 5));
        Assert.All(dots, d => Assert.Equal(dots[0][^d.Count..], d));
        // Where there is hardly any room, dots would only look like a mistake.
        Assert.DoesNotContain(".", Text(last + 2));
        Assert.EndsWith("i", Text(last + 2).TrimEnd('1', '2', ' '), StringComparison.Ordinal);
    }

    /// <summary>No validator notices entries that lead nowhere.</summary>
    [Fact]
    public void Entries_are_links()
    {
        using var pdf = Create(3, i => $"Heading {i}", linesBelow: 11);
        var contents = Tag.Read(pdf).OfType("TOC").Single();
        Assert.Equal("TOC(TOCI(Reference(Link[1](Span[Heading 0]))) TOCI(Reference(Link[2](Span[Heading 1]))) TOCI(Reference(Link[3](Span[Heading 2]))))", contents.ToString());
        // The dots are decoration.
        Assert.Contains(". . .", pdf.Pdf.GetPage(1).Text);

        foreach (var (i, link) in contents.OfType("Link").Index())
        {
            var area = Assert.Single(link.Areas);
            Assert.Equal($"h{i}", ((UglyToad.PdfPig.Tokens.StringToken)pdf.Get(area, "Dest")).Data);
            Assert.Equal($"Heading {i}, {i + 1}", ((UglyToad.PdfPig.Tokens.StringToken)pdf.Get(area, "Contents")).Data);
            // The whole width can be clicked.
            Assert.Equal((20, 280), (pdf.Number(area, "Rect/0"), pdf.Number(area, "Rect/2")));
            Assert.Equal(14, pdf.Number(area, "Rect/3") - pdf.Number(area, "Rect/1"), 0.02);
        }
    }

    [Fact]
    public void Deeper_levels_are_indented_and_left_out_beyond_the_limit()
    {
        int[] levels = [2, 3, 4, 2, 3];
        using var pdf = Create(5, i => $"{(char)('A' + i)}", linesBelow: 1, levelOf: i => levels[i], levels: 3);
        var contents = Tag.Read(pdf).OfType("TOCI").ToList();
        Assert.Equal(["A", "B", "D", "E"], contents.Select(c => c.OfType("Span").Single().Text));
        double Start(string letter) => pdf.Pdf.GetPage(1).Letters.First(l => l.Value == letter).StartBaseLine.X;
        // The outermost level that exists has no indent.
        Assert.Equal([20, 35, 20, 35], new[] { "A", "B", "D", "E" }.Select(l => Math.Round(Start(l), 1)));
        // They are bold, because there are others below them.
        Assert.Equal([true, false], new[] { "A", "B" }.Select(l => pdf.Pdf.GetPage(1).Letters.First(x => x.Value == l).FontName!.Contains("Bold", StringComparison.Ordinal)));
        using var same = Create(2, i => $"{(char)('A' + i)}", linesBelow: 1);
        Assert.DoesNotContain("Bold", same.Pdf.GetPage(1).Letters[0].FontName);
    }

    [Fact]
    public void An_entry_stays_with_those_below_it()
    {
        // 160 points are enough for 9 entries. With levels there is more space between them, and then for 7. The eighth belongs to the seventh.
        foreach (var (level, lastOnPage) in new[] { (1, "I"), (2, "F") })
        {
            using var pdf = Create(12, i => $"{(char)('A' + i)}", linesBelow: 1, levelOf: i => i == 7 ? level : 1);
            var entries = Tag.Read(pdf).OfType("TOCI").ToList();
            Assert.Equal(lastOnPage, entries.Last(e => e.OfType("Span").Single().Page == 1).OfType("Span").Single().Text);
        }
    }

    [Fact]
    public void Contents_without_headings_are_refused()
    {
        foreach (var levels in new[] { 1, 6 })
        {
            var message = Assert.Throws<DocumentException>(() => Write(new StackBlock([Contents(levels == 1 ? [new("a", "a", 2)] : [], levels)]), Page, [])).Message;
            Assert.Contains("doc.Heading", message);
        }
    }

    /// <summary>A title over more than a page makes no sense, but must not stop the document.</summary>
    [Fact]
    public void Extremely_long_titles_are_divided()
    {
        using var pdf = Create(2, i => string.Join(" ", Enumerable.Repeat("Lang", 300)), linesBelow: 1);
        Assert.Null(Check(pdf));
        Assert.Equal(600 * 2, Tag.Read(pdf).AllText.Split("Lang").Length - 1);
    }

    /// <summary>Compares the numbers in the contents with the pages of the headings in the file.</summary>
    private static string? Check(PdfInspector pdf)
    {
        var tags = Tag.Read(pdf);
        var numbers = tags.OfType("TOCI").Select(t => int.Parse(t.OfType("Link").Single().Text, CultureInfo.InvariantCulture)).ToList();
        var pages = tags.All.Where(t => t.Type is ['H', _]).Select(h => h.All.First(t => t.Page > 0).Page).ToList();
        return numbers.SequenceEqual(pages) ? null : $"The contents say {string.Join(" ", numbers)}, but the headings are on {string.Join(" ", pages)}.";
    }

    private static ContentsBlock Contents(IReadOnlyList<Anchor> headings, int levels = 3) => new(headings, 0, hasTitle: false, new() { Levels = levels, Text = Style, Dots = Style, Spacing = 3, GroupSpacing = 8 });

    private static PdfInspector Create(int headings, Func<int, string> titleOf, int linesBelow, PageTemplate? template = null, Func<int, int>? levelOf = null, int levels = 3)
    {
        var anchors = Enumerable.Range(0, headings).Select(i => new Anchor($"h{i}", titleOf(i), levelOf?.Invoke(i) ?? 1)).ToList();
        var blocks = anchors.SelectMany(a => (Block[])
        [
            // The levels do not start at 1 in every test, which only the document checks.
            new ParagraphBlock([new TextInline(a.Text, Style)], HorizontalAlignment.Left, headingLevel: levelOf is null ? a.HeadingLevel : 0) { Anchor = a },
            .. Enumerable.Range(0, linesBelow).Select(i => Paragraph($"{i}")),
        ]);
        return Write(new StackBlock([Contents(anchors, levels), .. blocks]), template ?? Page, anchors);
    }

    private static PdfInspector Write(Block body, PageTemplate template, IReadOnlyList<Anchor> headings)
    {
        var stream = new MemoryStream();
        var context = new LayoutContext([], MissingCharacterPolicy.Fail, _ => { }) { Headings = headings };
        new DocumentLayout(body, template, context).Write(new DocumentWriter(stream, SampleDocuments.Properties("Contents", "de-DE")));
        return new PdfInspector(stream.ToArray());
    }
}
