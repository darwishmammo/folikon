namespace Folikon.Samples.Guide;

internal static class TableSamples
{
    private sealed record Order(string Number, DateOnly Date, string Customer, decimal? Discount, decimal Amount);

    public static PdfDocument Typed(string folder)
    {
        var orders = new[]
        {
            new Order("A-1001", new(2026, 12, 1), "Bakery Miller", 0.05m, 1249.90m),
            new Order("A-1002", new(2026, 12, 3), "Garden centre Green & Sons, branch by the old station", null, 310m),
            new Order("A-1003", new(2026, 12, 9), "Hotel Bellevue", 0.1m, 8420.55m),
        };

        var document = Pdf.Create(doc =>
        {
            doc.Title("Orders").Culture("en-GB");
            doc.Heading("Orders in December");
            doc.Table(orders, t =>
            {
                t.Column("No.", x => x.Number).NoWrap();
                t.Column("Date", x => x.Date);
                t.Column("Customer", x => x.Customer);
                t.Column("Discount", x => x.Discount).AsPercent();
                t.Column("Amount", x => x.Amount).AsMoney("GBP").Bold();
                t.Subtotal("Net", orders.Sum(x => x.Amount));
                t.Subtotal("VAT 20%", orders.Sum(x => x.Amount) * 0.2m);
                t.Total("Total", orders.Sum(x => x.Amount) * 1.2m).Background(Color.FromHex("#E8F1FA"));
            });
        });
        document.Save(Path.Combine(folder, "orders.pdf"));
        return document;
    }

    public static PdfDocument Free(string folder)
    {
        var document = Pdf.Create(doc =>
        {
            doc.Title("Opening hours").Culture("en-GB");
            doc.Heading("Opening hours");
            doc.Table(t =>
            {
                t.Columns(ColumnSize.Fit, ColumnSize.Share(1), ColumnSize.Share(1));
                t.HeaderRow(r => { r.Cell("Day"); r.Cell("Shop"); r.Cell("Workshop"); });
                t.Row(r => { r.Cell("Mon–Thu").RowHeader(); r.Cell("9:00–18:00"); r.Cell("8:00–16:00"); });
                t.Row(r => { r.Cell("Fri").RowHeader(); r.Cell("9:00–20:00"); r.Cell("8:00–14:00"); });
                t.Row(r => { r.Cell("Sat").RowHeader(); r.Cell("Closed on the first Saturday of the month").Span(columns: 2).AlignCenter(); });
            });
        });
        document.Save(Path.Combine(folder, "hours.pdf"));
        return document;
    }
}
