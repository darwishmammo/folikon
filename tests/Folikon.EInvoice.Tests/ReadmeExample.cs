namespace Folikon.EInvoice.Tests;

internal static class ReadmeExample
{
    public static void Run(string path)
    {
        // <example>
        var invoice = new Invoice
        {
            Number = "2026-117",
            Date = new(2026, 12, 28),
            Culture = "de-DE",
            Seller = new() { Name = "Muster Werkzeug GmbH", Address = new("Industriestraße 12", "50667", "Köln", "DE"), VatId = "DE123456789" },
            Buyer = new() { Name = "Schreinerei Groß & Söhne", Address = new("Lindenallee 8", "10115", "Berlin", "DE") },
            DeliveryDate = new(2026, 12, 21),
            Lines =
            [
                new("Akku-Bohrschrauber BS 18", 2, Unit.Piece, 189.00m, Vat.Standard(0.19m)) { Discounts = [Adjustment.Percent(0.10m, "Rabatt")] },
                new("Fachbuch „Moderne Tischverbindungen“", 1, Unit.Piece, 34.90m, Vat.Standard(0.07m)),
            ],
            Payment = new() { DueDate = new(2027, 1, 27), Iban = "DE89 3704 0044 0532 0130 00" },
        };
        invoice.SavePdf(path);
        // </example>
    }
}
