namespace Folikon.Samples.Guide;

internal static class PagesSample
{
    public static PdfDocument Create(string folder)
    {
        var months = Enumerable.Range(1, 12).Select(m => (Name: new DateOnly(2026, m, 1), North: 900m + 37 * m, South: 1200m - 21 * m, West: 640m + 5 * m)).ToList();

        var document = Pdf.Create(doc =>
        {
            doc.Title("Annual report 2026").Culture("en-GB");
            doc.Page(PageSize.A4).Margins(22.Mm);
            doc.FirstPageHeader(h => h.Paragraph("Example Ltd").Bold());
            doc.Header(h => h.Paragraph("Annual report 2026").AlignRight());
            doc.Footer(f => { f.Line(); f.PageNumbers("Page {0} of {1}").AlignCenter(); });

            doc.Heading("Annual report 2026");
            doc.TableOfContents();
            doc.PageBreak();

            doc.Heading("Summary");
            doc.Row(r =>
            {
                r.Share(2, c => c.Paragraph("The north has grown every month. The south has lost customers to a new competitor."));
                r.Item(c => c.Box(b => b.Paragraph("Best month: December")).Padding(6.Pt).Border());
            });
            doc.KeepTogether(k =>
            {
                k.Heading("Next steps", 2);
                k.List(l => l.Item("Open a second shop in the north.").Item("Visit all customers in the south."));
            });

            doc.Section(s =>
            {
                s.Page(PageSize.A4.Landscape());
                s.Heading("Figures");
                s.Table(months, t =>
                {
                    t.Column("Month", x => x.Name);
                    t.Column("North", x => x.North).AsMoney("GBP");
                    t.Column("South", x => x.South).AsMoney("GBP");
                    t.Column("West", x => x.West).AsMoney("GBP");
                });
            });
        });
        document.Save(Path.Combine(folder, "annual-report.pdf"));
        return document;
    }
}
