using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Folikon.Core.Tests;
using Folikon.Samples;

namespace Folikon.Tests;

public class InvoiceTests
{
    /// <summary>Reads the amounts back from the pages and adds them up, as an accountant would.</summary>
    [Theory, InlineData("de", 5), InlineData("de", 60), InlineData("fr", 300)]
    public void Totals_on_the_page_are_the_totals_of_the_lines(string language, int lines)
    {
        using var pdf = new PdfInspector((language == "de" ? InvoiceSample.German(lines) : InvoiceSample.French(lines)).ToArray());
        var rows = pdf.Pdf.GetPages().SelectMany(p => p.Letters.GroupBy(l => Math.Round(l.StartBaseLine.Y, 1)).OrderByDescending(g => g.Key)
            .Select(g => string.Concat(g.OrderBy(l => l.StartBaseLine.X).Select(l => l.Value)))).ToList();
        // A row ends with its amount. Amounts in France have narrow spaces instead of dots.
        var amounts = rows.Select(r => (Row: r, Match: Regex.Match(r, @"(?<rate>[\d,]+)\u00A0%\s*(?<amount>[\d.\u202F]+,\d\d)\u00A0€$"))).Where(r => r.Match.Success && char.IsDigit(r.Row[0])).ToList();

        Assert.Equal(lines, amounts.Count);
        var byRate = amounts.GroupBy(a => Read(a.Match.Groups["rate"].Value)).ToDictionary(g => g.Key, g => g.Sum(a => Read(a.Match.Groups["amount"].Value)));
        var net = byRate.Values.Sum();
        var tax = byRate.Sum(r => Math.Round(r.Key / 100 * r.Value, 2, MidpointRounding.AwayFromZero));
        Assert.Equal(net, TotalAfter(language == "de" ? "Nettobetrag" : "Total HT"));
        Assert.Equal(net + tax, TotalAfter(language == "de" ? "Rechnungsbetrag" : "Total TTC"));

        decimal TotalAfter(string label) => Read(Regex.Match(rows.Last(r => r.StartsWith(label, StringComparison.Ordinal) && r.EndsWith('€')), @"([\d.\u202F]+,\d\d)\u00A0€$").Groups[1].Value);
        static decimal Read(string text) => decimal.Parse(text.Replace(".", "").Replace("\u202F", "").Replace(',', '.'), CultureInfo.InvariantCulture);
    }

    [Fact]
    public void A_thousand_page_table_is_streamed()
    {
        const int rows = 11_500, maxWaiting = 1024 * 1024;
        var clock = Stopwatch.StartNew();
        var stream = new ObservingStream();
        Pdf.Create(doc =>
        {
            // Small pages, so that there are many of them without too many rows.
            DocumentTests.Start(doc).Page(PageSize.A5.Landscape()).Footer(f => f.PageNumbers("{0}"));
            doc.Table(Enumerable.Range(1, rows), t =>
            {
                t.Column("Number", x => x);
                t.Column("Name", x => $"Item {x % 500}");
                t.Column("Date", x => new DateOnly(2027, 1, 1).AddDays(x % 365));
                t.Column("Quantity", x => x % 100).AsNumber(1);
                t.Column("Amount", x => x * 1.1m).AsMoney("EUR");
            });
        }).Save(stream);

        // Every page is sent when it is finished, so no single piece is large.
        Assert.InRange(stream.Pieces, 1000, 1200);
        Assert.InRange(stream.LargestPiece, 1, maxWaiting);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(60), $"Took {clock.Elapsed}.");
    }

    private sealed class ObservingStream : MemoryStream
    {
        public int Pieces { get; private set; }
        public int LargestPiece { get; private set; }

        public override void Write(ReadOnlySpan<byte> buffer) => (Pieces, LargestPiece) = (Pieces + 1, Math.Max(LargestPiece, buffer.Length));
    }
}
