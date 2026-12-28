namespace Folikon.Tests;

internal static class ReadmeReportExample
{
    private sealed record Row(string Month, decimal South, decimal North);

    public static void Run(string path, string cover, string chart)
    {
        var rows = Enumerable.Range(1, 40).Select(i => new Row($"Monat {i}", 1000m + i, 900m - i));

        // <example>
        Pdf.Create(doc =>
        {
            doc.Title("Umsatzbericht 2026").Culture("de-DE");
            doc.FirstPageBackground(ImageSource.FromFile(cover));             // an SVG or a PNG
            doc.Footer(f => f.PageNumbers("Seite {0} von {1}"));

            doc.Heading("Inhalt");
            doc.TableOfContents(levels: 2);                                   // page numbers, dots, links
            doc.PageBreak();

            doc.Heading("Umsatz nach Region").Anchor("regionen");             // headings become bookmarks by themselves
            doc.Image(chart, alt: "Umsatz je Region, Süd führt mit 41 %");
            doc.List(l =>
            {
                l.Item("Süd wächst weiter.");
                l.Item(i => { i.Paragraph("Nord verliert:"); i.NumberedList(n => { n.Item("Lieferzeiten"); n.Item("Preise"); }); });
            });
            doc.Paragraph(p => p.Text("Quelle: ").Text("Statistisches Amt").Link("https://www.example.org/")
                .Text(", Details in ").Text("Anhang A").LinkTo("anhang").Text("."));

            doc.Section(s =>
            {
                s.Page(PageSize.A4.Landscape()).Margins(12.Mm);
                s.Heading("Anhang A").Anchor("anhang");
                s.Table(rows, t =>
                {
                    t.Column("Monat", x => x.Month);
                    t.Column("Süd", x => x.South).AsMoney("EUR");
                    t.Column("Nord", x => x.North).AsMoney("EUR");
                });
            });
            doc.Heading("Ausblick");                                          // portrait again
        }).Save(path);
        // </example>
    }
}
