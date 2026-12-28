using Folikon.EInvoice;

namespace Examples;

/// <summary>Stands for your database. All companies are made up.</summary>
internal static class Invoices
{
    private static readonly Invoice Good = new()
    {
        Number = "2026-117",
        Date = new(2026, 12, 28),
        Culture = "de-DE",
        Seller = new() { Name = "Muster Werkzeug GmbH", Address = new("Industriestraße 12", "50667", "Köln", "DE"), VatId = "DE123456789" },
        Buyer = new() { Name = "Schreinerei Groß & Söhne", Address = new("Lindenallee 8", "10115", "Berlin", "DE") },
        DeliveryDate = new(2026, 12, 21),
        Lines = [new("Akku-Bohrschrauber BS 18", 2, Unit.Piece, 189.00m, Vat.Standard(0.19m)), new("Beratung vor Ort", 1.5m, Unit.Hour, 80.00m, Vat.Standard(0.19m))],
        Payment = new() { DueDate = new(2027, 1, 27), Iban = "DE89 3704 0044 0532 0130 00" },
    };

    /// <summary>It does not say when to pay, and its IBAN has a typing mistake.</summary>
    private static readonly Invoice Wrong = Good with { Number = "2026-118", Payment = new() { Iban = "DE89 3704 0044 0532 0130 01" } };

    public static Invoice? Find(string number) => new[] { Good, Wrong }.FirstOrDefault(i => i.Number == number);
}
