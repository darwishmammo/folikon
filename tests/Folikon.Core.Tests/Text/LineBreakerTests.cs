using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using Folikon.Core.Text;

namespace Folikon.Core.Tests.Text;

public class LineBreakerTests
{
    /// <summary>The Unicode Consortium's own test file: "× 0061 ÷ 0062 ÷ # comment", where ÷ allows a break.</summary>
    [Fact]
    public void Matches_every_line_of_the_Unicode_test_file()
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "LineBreakTest-17.0.0.txt.gz"));
        using var reader = new StreamReader(new GZipStream(file, CompressionMode.Decompress), Encoding.UTF8);
        var (count, failures) = (0, new List<string>());
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            count++;
            var parts = line[..line.IndexOf('\t')].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var text = new StringBuilder();
            var expected = new List<bool>();
            for (var i = 1; i < parts.Length; i += 2)
            {
                var character = char.ConvertFromUtf32(int.Parse(parts[i], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                text.Append(character);
                if (character.Length == 2) expected.Add(false);
                expected.Add(parts[i + 1] == "÷");
            }
            if (!LineBreaker.Find(text.ToString()).Select(b => b != LineBreak.No).SequenceEqual(expected)) failures.Add(line);
        }
        Assert.Equal(19_338, count);
        Assert.True(failures.Count == 0, $"{failures.Count} lines differ, for example:\n{string.Join("\n", failures.Take(5))}");
    }

    [Theory, InlineData("1.234,50\u00A0€"), InlineData("1\u202F234,50\u00A0€"), InlineData("\u22121\u00A0234,50\u00A0kr"), InlineData("€\u00A0-1.234,50"),
        InlineData("CHF-1'234.50"), InlineData("31.12.2026"), InlineData("19\u00A0%"), InlineData("DE89370400440532013000"), InlineData("(12)")]
    public void Amounts_dates_and_references_stay_whole(string text)
    {
        var breaks = LineBreaker.Find(text);

        Assert.All(breaks[..^1], b => Assert.Equal(LineBreak.No, b));
        Assert.Equal(LineBreak.Required, breaks[^1]);
    }

    [Theory, InlineData("Donau\u00ADdampf schiff", "5 11 17!"), InlineData("a\r\nb\nc", "2! 4! 5!"), InlineData("Vor- und Nachteile", "4 8 17!"),
        InlineData("\"Größe\" (cm)", "7 11!"), InlineData("www.example.com/invoices/2026", "15 24 28!"), InlineData("", ""), InlineData("😀 x", "2 3!")]
    public void Finds_the_places_in_ordinary_text(string text, string expected) => Assert.Equal(expected,
        string.Join(" ", LineBreaker.Find(text).Index().Where(b => b.Item != LineBreak.No).Select(b => $"{b.Index}{(b.Item == LineBreak.Required ? "!" : "")}")));

    [Fact]
    public void Long_unusual_texts_take_no_longer_per_character()
    {
        var clock = Stopwatch.StartNew();
        foreach (var part in new[] { "1,", "🇩", " ", "\"", "\u0301", "a" }) LineBreaker.Find(string.Concat(Enumerable.Repeat(part, 200_000)));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"Took {clock.Elapsed}.");
    }
}
