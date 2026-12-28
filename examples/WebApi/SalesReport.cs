using Folikon;

namespace Examples;

public static class SalesReport
{
    public static PdfDocument Create(int year, ISales sales)
    {
        var rows = sales.In(year).ToList();
        return Pdf.Create(doc =>
        {
            doc.Title($"Umsätze {year}").Culture("de-DE");
            doc.Footer(f => f.PageNumbers("Seite {0} von {1}").AlignRight());
            doc.Heading($"Umsätze {year}");
            doc.Table(rows, t =>
            {
                t.Column("Datum", s => s.Date);
                t.Column("Kunde", s => s.Customer);
                t.Column("Artikel", s => s.Article);
                t.Column("Menge", s => s.Quantity).AsNumber();
                t.Column("Betrag", s => s.Amount).AsMoney("EUR");
                t.Total("Summe", rows.Sum(s => s.Amount));
            });
            doc.Heading("Kommentar des Vertriebs", 2);
            doc.Paragraph(sales.CommentOn(year));
        });
    }
}
