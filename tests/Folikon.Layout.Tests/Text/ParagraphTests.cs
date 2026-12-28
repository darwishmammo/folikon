using System.Diagnostics;
using Folikon.Core.Documents;
using Folikon.Core.Fonts;
using Folikon.Core.Tests.Fonts;
using Folikon.Layout.Text;
using Folikon.Tests.Shared;
using UglyToad.PdfPig.Tokens;
using static Folikon.Layout.Tests.LayoutTest;

namespace Folikon.Layout.Tests.Text;

public class ParagraphTests
{
    private const string German = "Sehr geehrte Frau Müller, vielen Dank für Ihren Auftrag. Wir liefern die bestellten Schrauben und Unterlegscheiben "
        + "bis Ende Januar an Ihre Niederlassung in Köln und berechnen dafür wie vereinbart keine Versandkosten.";

    [Fact]
    public void Fills_lines_without_exceeding_the_width()
    {
        for (var width = 90; width <= 300; width++)
        {
            var lines = Lines(Paragraph(German), width);

            Assert.Equal(German, string.Concat(lines.Select(l => l.Text)));
            Assert.All(lines, l => Assert.InRange(l.VisibleWidth, 1, width + 0.001));
            foreach (var (line, next) in lines.Zip(lines.Skip(1)))
            {
                var withNextWord = Lines(Paragraph(line.Text + next.Text.Split(' ')[0]), 10_000);
                Assert.True(Assert.Single(withNextWord).VisibleWidth > width, $"At {width}, \"{next.Text}\" could start on the line \"{line.Text}\".");
            }
        }
    }

    /// <summary>At the end of a line, a letter has no neighbour whose shape or distance could depend on it.</summary>
    [Fact]
    public void Letters_alone_have_the_width_that_shaping_gives()
    {
        var context = Context();
        foreach (var (language, text) in EuText.Sentences.Append(new("sr", "ћирилица fi ffl e\u0301 m\u0303 — б д")))
        {
            foreach (var style in new[] { Style, Style with { Size = 14.3 }, Style with { Bold = true }, Style with { Italic = true, Size = 7 } }.Select(s => s with { Language = language }))
            {
                var letters = System.Globalization.StringInfo.GetTextElementEnumerator(text);
                while (letters.MoveNext())
                {
                    var letter = letters.GetTextElement();
                    if (string.IsNullOrWhiteSpace(letter)) continue;
                    var expected = context.Shape(letter, style).Sum(r => r.Glyphs.Sum(g => g.AdvanceX) * style.Size / r.Font.UnitsPerEm);
                    // The second answer comes from memory.
                    Assert.Equal((expected, expected), (context.WidthAlone(letter, style), context.WidthAlone(letter, style)));
                }
            }
        }
    }

    /// <summary>Shaping is the most expensive part of a document.</summary>
    [Fact]
    public void Measuring_a_text_needs_little_memory()
    {
        var text = string.Concat(Enumerable.Repeat(German + " ", 60));
        var context = Context();
        Paragraph(text).MeasureWidth(context);
        var other = text.Replace('ü', 'ö');
        var before = GC.GetAllocatedBytesForCurrentThread();
        Paragraph(other).MeasureWidth(context);
        var perLetter = (GC.GetAllocatedBytesForCurrentThread() - before) / (double)other.Length;
        TestContext.Current.TestOutputHelper?.WriteLine($"{perLetter:0} bytes");
        Assert.True(perLetter < 185, $"{perLetter:0} bytes for each letter.");
    }

    [Theory, InlineData(55), InlineData(90), InlineData(200)]
    public void Keeps_every_character(double width)
    {
        foreach (var (language, text) in EuText.Sentences)
        {
            using var pdf = Draw(Paragraph(text, style: Style with { Language = language }), width, 2000);
            // Lines that end inside a word have no space, and none that ends after a word lacks it.
            Assert.Equal(text, string.Concat(LinesOf(pdf)));
        }
    }

    [Fact]
    public void Newlines_start_a_new_line_and_tabs_count_as_a_space()
    {
        using var pdf = Draw(Paragraph("a\r\nb\n\nc\td\n"), 200, 200);

        // Without the spaces, screen readers would read "ab" as one word.
        Assert.Equal(["a ", "b ", " ", "c d"], LinesOf(pdf));
        Assert.Equal(4 * 14, Paragraph("a\r\nb\n\nc\td\n").Place(new(200, 200, true), Context()).Part!.Height, 3);
    }

    [Fact]
    public void Shows_a_hyphen_where_a_soft_hyphen_breaks_the_line()
    {
        const string text = "Donau\u00ADdampf\u00ADschiff";
        Assert.Equal(["Donaudampfschiff"], LinesOf(Draw(Paragraph(text), 200, 100)));

        using var pdf = Draw(Paragraph(text), 45, 100);
        Assert.Equal(["Donau-", "dampf-", "schiff"], LinesOf(pdf));
        var actualTexts = pdf.Pdf.GetPage(1).GetMarkedContents().SelectMany(m => m.Children.Prepend(m)).Select(m => m.ActualText).Where(t => t is not null);
        Assert.Equal(["\u00AD", "\u00AD"], actualTexts);

        // There is always room for the hyphen.
        for (var width = 30; width < 100; width++) Assert.All(Lines(Paragraph(text), width), l => Assert.InRange(l.VisibleWidth, 1, width + 0.001));
    }

    [Fact]
    public void A_ligature_is_undone_where_the_line_breaks_inside_it()
    {
        var word = "Schif\u00ADfahrt";
        Assert.Contains("ff", Letters(Draw(Paragraph(word), 200, 100)));

        var broken = Draw(Paragraph(word), 35, 100);
        Assert.Equal(["Schif-", "fahrt"], LinesOf(broken));
        Assert.DoesNotContain("ff", Letters(broken));

        static IEnumerable<string> Letters(Core.Tests.PdfInspector pdf) => pdf.Pdf.GetPage(1).Letters.Select(l => l.Value);
    }

    [Fact]
    public void A_word_wider_than_the_line_is_broken_between_letters()
    {
        const string iban = "DE89370400440532013000";
        var lines = Lines(Paragraph(iban), 50);
        Assert.True(lines.Count >= 3);
        Assert.Equal(iban, string.Concat(lines.Select(l => l.Text)));
        Assert.All(lines, l => Assert.InRange(l.VisibleWidth, 1, 50.001));

        // The word starts on a line of its own, and a letter keeps its accents.
        Assert.Equal("Konto ", Lines(Paragraph("Konto " + iban), 60)[0].Text);
        Assert.All(Lines(Paragraph(string.Concat(Enumerable.Repeat("m\u0303", 30))), 50), l => Assert.True(l.Text.Length % 2 == 0));
    }

    [Fact]
    public void Text_that_must_stay_whole_gives_an_error_if_it_does_not_fit()
    {
        var amount = Paragraph("1.234,50\u00A0€", wrapping: Wrapping.BetweenWords);
        var needed = Lines(amount, 1000)[0].VisibleWidth;
        Assert.Single(Lines(amount, needed));

        var message = Assert.Throws<DocumentException>(() => Lines(Paragraph("1.234,50\u00A0€", wrapping: Wrapping.BetweenWords), 30)).Message;
        Assert.Contains("\"1.234,50\u00A0€\"", message);
        Assert.Contains(FormattableString.Invariant($"{needed:0.#}"), message);
        Assert.Contains("30", message);

        Assert.Contains("too narrow", Assert.Throws<DocumentException>(() => Lines(Paragraph("W"), 2)).Message);
    }

    [Theory, InlineData("1.234.567,50\u00A0€"), InlineData("€1,234,567.50"), InlineData("-1\u202F234\u202F567,50\u00A0€"), InlineData("CHF-1'234'567.50"), InlineData("SEK\u00A01,234,567.50"),
        InlineData("1.234.567,50\u00A0kr."), InlineData("1023456789"), InlineData("12345,75"), InlineData("31.12.2026"), InlineData("2026-12-31"), InlineData("(1.234.567,50)"), InlineData("2027.\u00A001.\u00A005.")]
    public void Numbers_in_ordinary_text_are_never_divided(string number)
    {
        // The rest of the text may break anywhere.
        var paragraph = Paragraph($"Donaudampfschifffahrt {number}, bitte");
        var whole = Lines(Paragraph(number), 1000)[0].VisibleWidth;
        Assert.InRange(paragraph.MeasureWidth(Context()).Least, whole, whole + 5);
        Assert.Contains(Lines(paragraph, whole + 5), l => l.Text.Contains(number, StringComparison.Ordinal));
        Assert.Contains(number, Assert.Throws<DocumentException>(() => Lines(paragraph, whole - 5)).Message);
    }

    [Theory, InlineData("DE89370400440532013000"), InlineData("ABC-12345-XYZ"), InlineData("210000000003139471430009017"), InlineData("12345ABCDEFGH"), InlineData("www.example.com")]
    public void Other_long_words_still_wrap(string word) => Assert.True(Lines(Paragraph(word), 30).Count > 1);

    [Theory, InlineData("Left", 0), InlineData("Center", 0.5), InlineData("Right", 1)]
    public void Aligns_lines(string name, double share)
    {
        var alignment = Enum.Parse<HorizontalAlignment>(name);
        using var pdf = Draw(Paragraph(German, alignment), 150, 400);
        var lines = Lines(Paragraph(German), 150);
        var starts = pdf.Pdf.GetPage(1).Letters.GroupBy(l => Math.Round(l.StartBaseLine.Y, 2)).OrderByDescending(g => g.Key).Select(g => g.First().StartBaseLine.X).ToList();

        Assert.Equal(lines.Count, starts.Count);
        Assert.All(lines.Zip(starts), l => Assert.Equal((150 - l.First.VisibleWidth) * share, l.Second, 2));
    }

    [Fact]
    public void Lines_have_the_height_of_their_largest_style()
    {
        var large = Style with { Size = 20 };
        ParagraphBlock mixed = new([new TextInline("small ", Style), new TextInline("LARGE ", large), new TextInline("small", Style)], HorizontalAlignment.Left);
        var lines = Lines(mixed, 90);
        Assert.Equal([28, 14], lines.Select(l => Math.Round(l.Height, 3)));

        // As in CSS: the room beyond the font's own height is divided equally above and below.
        var font = DefaultFonts.Regular;
        var ownHeight = (font.Ascender - font.Descender) / 1000.0 * 10;
        Assert.Equal((14 - ownHeight) / 2 + font.Ascender / 100.0, lines[1].Baseline, 6);
        using var pdf = Draw(Paragraph("a"), 100, 100);
        Assert.Equal(100 - lines[1].Baseline, pdf.Pdf.GetPage(1).Letters[0].StartBaseLine.Y, 3);
    }

    [Fact]
    public void Lines_keep_their_height_if_a_character_comes_from_another_font()
    {
        var company = new FontFamily(TestFonts.Without(TestFonts.SourceSans, "\u2212"));
        var style = Style with { Font = company };

        Assert.Equal(Lines(Paragraph("5", style: style), 100)[0].Height, Lines(Paragraph("\u22125", style: style), 100)[0].Height);
        using var pdf = Draw(Paragraph("\u22125", style: style), 100, 100);
        Assert.Equal(["\u22125"], LinesOf(pdf));
        Assert.Equal(["NotoSans-Regular", "SourceSans3-Regular-Identity-H"], pdf.Pdf.GetPage(1).Letters.Select(l => l.FontName!.Split('+')[1]));
    }

    [Fact]
    public void Leaves_at_least_two_lines_on_each_page()
    {
        Assert.Equal((3, 2), Split(5, space: 4));
        Assert.Equal((2, 2), Split(4, space: 3));
        Assert.Equal((2, 0), Split(2, space: 2));
        Assert.Equal((0, 3), Split(3, space: 2));
        Assert.Equal((0, 2), Split(2, space: 1));
        Assert.Equal((0, 5), Split(5, space: 1));

        // A fresh page offers no more, so something must be placed.
        Assert.Equal((1, 2), Split(3, space: 1, isFresh: true));
        Assert.Equal((1, 2), Split(3, space: 2, isFresh: true));
        Assert.Equal((1, 1), Split(2, space: 1, isFresh: true));
        Assert.Contains("14 points", Assert.Throws<DocumentException>(() => Split(2, space: 0, isFresh: true)).Message);

        static (int Placed, int Left) Split(int lines, int space, bool isFresh = false)
        {
            var paragraph = Paragraph(string.Join("\n", Enumerable.Repeat("a", lines)));
            var (part, rest) = paragraph.Place(new(100, space * 14 + 0.0001, isFresh), Context());
            Assert.True(part is not null || rest is not null);
            var left = rest is null ? 0 : ((ParagraphFragment)rest.Place(new(100, 1000, true), Context()).Part!).Lines.Count;
            return (part is null ? 0 : ((ParagraphFragment)part).Lines.Count, left);
        }
    }

    [Fact]
    public void Continues_on_the_next_page_as_one_paragraph_even_if_that_is_narrower()
    {
        var context = Context();
        var first = Paragraph(German).Place(new(150, 60, true), context);
        var second = first.Rest!.Place(new(120, 1000, true), context);

        Assert.Equal(German, string.Concat(((ParagraphFragment)first.Part!).Lines.Concat(((ParagraphFragment)second.Part!).Lines).Select(l => l.Text)));
        Assert.All(((ParagraphFragment)second.Part!).Lines, l => Assert.InRange(l.VisibleWidth, 1, 120.001));

        using var pdf = Draw(Paragraph(German), 150, 60);
        Assert.True(pdf.Pdf.NumberOfPages > 1);
        Assert.Single(pdf.Get<ArrayToken>(pdf.Catalog, "StructTreeRoot/K/K").Data);
    }

    [Fact]
    public void A_missing_font_style_is_an_error()
    {
        var company = new FontFamily(FontFace.Load(TestFonts.SourceSans));

        var message = Assert.Throws<DocumentException>(() => Lines(Paragraph("a", style: Style with { Font = company, Bold = true, Italic = true }), 100)).Message;

        Assert.Contains("'Source Sans 3'", message);
        Assert.Contains("bold italic", message);
    }

    [Fact]
    public void Text_in_another_language_gets_its_own_element()
    {
        var french = Style with { Language = "fr-FR" };
        using var mixed = Draw(new ParagraphBlock([new TextInline("Er sagte ", Style), new TextInline("bonjour", french), new TextInline(".", Style)], HorizontalAlignment.Left), 300, 100);
        var paragraph = mixed.Get(mixed.Catalog, "StructTreeRoot/K/K/0");
        Assert.Equal(("P", "Span", "fr-FR"), (mixed.Name(paragraph, "S"), mixed.Name(paragraph, "K/1/S"), mixed.Get<StringToken>(paragraph, "K/1/Lang").Data));
        Assert.Equal(3, mixed.Get<ArrayToken>(paragraph, "K").Data.Count);

        using var whole = Draw(Paragraph("Bonjour", style: french), 300, 100);
        Assert.Equal("fr-FR", whole.Get<StringToken>(whole.Catalog, "StructTreeRoot/K/K/0/Lang").Data);
        Assert.IsType<NumericToken>(whole.Get(whole.Catalog, "StructTreeRoot/K/K/0/K/0"));
    }

    [Theory, InlineData(null), InlineData(""), InlineData("  "), InlineData("\n")]
    public void An_empty_paragraph_takes_no_space_and_is_not_read(string? text)
    {
        var (part, rest) = Paragraph(text).Place(new(100, 0, false), Context());

        Assert.Equal((0, null), (part!.Height, rest));
        using var pdf = Draw(new ParagraphBlock([new TextInline(text, Style)], HorizontalAlignment.Left, headingLevel: 3), 100, 100);
        Assert.False(((DictionaryToken)pdf.Get(pdf.Catalog, "StructTreeRoot/K")).Data.ContainsKey("K"));
    }

    [Fact]
    public void Headings_are_tagged_and_stay_with_the_next_block()
    {
        var heading = new ParagraphBlock([new TextInline("Title", Style)], HorizontalAlignment.Left, headingLevel: 1);
        Assert.True(heading.StaysWithNext);
        Assert.False(Paragraph("a").StaysWithNext);
        using var pdf = Draw(heading, 100, 100);
        Assert.Equal("H1", pdf.Name(pdf.Catalog, "StructTreeRoot/K/K/0/S"));
    }

    [Fact]
    public void Knows_the_widths_it_needs()
    {
        var context = Context();
        double Width(string text) => Lines(Paragraph(text), 10_000)[0].VisibleWidth;

        var needs = Paragraph("Die Unterlegscheibe ist da\nJa").MeasureWidth(context);
        Assert.Equal(Width("Die Unterlegscheibe ist da"), needs.Full, 6);
        Assert.Equal(Width("Unterlegscheibe"), needs.Comfortable, 6);
        Assert.InRange(needs.Least, 5, 10);
        // Exactly enough is enough.
        Assert.Equal(2, Lines(Paragraph("Die Unterlegscheibe ist da\nJa"), needs.Full).Count);
        Assert.Contains(Lines(Paragraph("Die Unterlegscheibe ist da"), needs.Comfortable), l => l.Text.TrimEnd() == "Unterlegscheibe");
        Assert.NotEmpty(Lines(Paragraph("Die Unterlegscheibe ist da"), needs.Least));

        var amount = Paragraph("1.234,50\u00A0€", wrapping: Wrapping.BetweenWords).MeasureWidth(context);
        Assert.Equal((amount.Full, amount.Full), (amount.Least, amount.Comfortable));
        Assert.Equal(new WidthNeeds(0, 0, 0), Paragraph("").MeasureWidth(context));
    }

    [Fact]
    public void Shows_page_numbers()
    {
        var context = Context();
        (context.PageNumber, context.PageCount) = (3, 12);
        var block = new ParagraphBlock([new TextInline("Seite ", Style), new PageNumberInline(Style), new TextInline(" von ", Style), new PageCountInline(Style)], HorizontalAlignment.Left);

        Assert.Equal("Seite 3 von 12", Text());
        context.PageNumber = 4;
        Assert.Equal("Seite 4 von 12", Text());

        string Text() => ((ParagraphFragment)block.Place(new(200, 50, true), context).Part!).Lines.Single().Text;
    }

    [Fact]
    public void Control_characters_give_a_DocumentException() =>
        Assert.Contains("U+0001", Assert.Throws<DocumentException>(() => Lines(Paragraph("a\u0001"), 100)).Message);

    [Fact]
    public void Missing_characters_are_reported_once_for_each_document()
    {
        var reported = new List<Diagnostic>();
        var context = Context(reported);
        for (var i = 0; i < 3; i++) Paragraph($"{i} 漢").Place(new(100, 100, true), context);
        Paragraph("漢", style: Style with { Bold = true }).Place(new(100, 100, true), context);

        Assert.Single(reported);
    }

    [Fact]
    public void Very_long_texts_without_spaces_stay_fast()
    {
        var clock = Stopwatch.StartNew();
        foreach (var part in new[] { "a", "f\u00AD", "ab ", "-" }) Lines(Paragraph(string.Concat(Enumerable.Repeat(part, 20_000))), 100);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), $"Took {clock.Elapsed}.");
    }
}
