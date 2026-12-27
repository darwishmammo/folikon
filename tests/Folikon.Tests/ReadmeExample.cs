namespace Folikon.Tests;

internal static class ReadmeExample
{
    private sealed record Line(string Text, decimal Quantity, decimal Total);

    public static void Run(string path)
    {
        var lines = new[] { new Line("Beratung", 12.5m, 1500m), new Line("Schulung", 1m, 480m) };
        var due = new DateOnly(2027, 1, 31);

        // <example>
        Pdf.Create(doc =>
        {
            doc.Title("Rechnung 2026-117");
            doc.Culture("de-DE");
            doc.Footer(f => f.PageNumbers("Seite {0} von {1}"));

            doc.Paragraph("Kunde GmbH\nHauptstraße 1\n10115 Berlin");
            doc.Heading("Rechnung 2026-117");
            doc.Table(lines, t =>
            {
                t.Column("Leistung", x => x.Text);
                t.Column("Menge", x => x.Quantity).AsNumber(decimals: 2);
                t.Column("Betrag", x => x.Total).AsMoney("EUR");
                t.Total("Gesamtbetrag", lines.Sum(x => x.Total));
            });
            doc.Paragraph(p => p.Text("Zahlbar bis ").Text(doc.Format.LongDate(due)).Bold());
        }).Save(path);
        // </example>
    }
}
