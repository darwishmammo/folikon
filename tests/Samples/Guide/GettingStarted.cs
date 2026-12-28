namespace Folikon.Samples.Guide;

internal static class GettingStarted
{
    private sealed record Item(string Name, int Quantity, decimal Price)
    {
        public decimal Amount => Quantity * Price;
    }

    public static PdfDocument Quote(string folder)
    {
        var items = new[] { new Item("Oak table, 180 cm", 1, 890m), new Item("Oak chair", 6, 145.50m) };
        var validUntil = new DateOnly(2027, 1, 31);

        var document = Pdf.Create(doc =>
        {
            doc.Title("Quote 2026-042").Culture("en-GB");
            doc.Footer(f => f.PageNumbers("Page {0} of {1}"));

            doc.Heading("Quote 2026-042");
            doc.Paragraph("Dear Ms Jones,\nthank you for your interest. We can offer you:");
            doc.Table(items, t =>
            {
                t.Column("Item", x => x.Name);
                t.Column("Quantity", x => x.Quantity).AsNumber();
                t.Column("Price", x => x.Price).AsMoney("GBP");
                t.Column("Amount", x => x.Amount).AsMoney("GBP");
                t.Total("Total", items.Sum(x => x.Amount));
            });
            doc.Paragraph(p => p.Text("This offer is valid until ").Text(doc.Format.LongDate(validUntil)).Bold().Text("."));
        });
        document.Save(Path.Combine(folder, "quote.pdf"));
        return document;
    }

    public static async Task Save(PdfDocument document, Stream stream, CancellationToken cancellationToken)
    {
        document.Save(stream);                                  // any stream, which stays open
        await document.SaveAsync(stream, cancellationToken);    // does not block while it waits for the stream
        byte[] bytes = document.ToArray();                      // in memory

        foreach (var warning in document.Warnings) Console.WriteLine($"{warning.Code}: {warning.Message}");
        GC.KeepAlive(bytes);
    }

    // Reusable parts are ordinary methods. ContainerBuilder is the document itself, a column, a box or a table cell.
    public static void Address(ContainerBuilder c, string name, string street, string city)
    {
        c.Paragraph(name).Bold().SpaceAfter(0);
        c.Paragraph($"{street}\n{city}");
    }
}
