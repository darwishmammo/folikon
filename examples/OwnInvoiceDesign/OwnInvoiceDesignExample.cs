using Folikon.EInvoice;

namespace Examples;

/// <summary>An electronic invoice in a design of its own, which is in <see cref="StudioDesign"/>. All companies are made up.</summary>
public static class OwnInvoiceDesignExample
{
    public static Invoice Invoice { get; } = new()
    {
        Number = "AN-2027-007",
        Date = new(2027, 1, 14),
        Culture = "de-DE",
        Seller = new()
        {
            Name = "Atelier Nordlicht GbR",
            Address = new("Speicherstraße 40", "20457", "Hamburg", "DE"),
            VatId = "DE123456789",
            Email = "hallo@nordlicht.example",
            ElectronicAddress = ElectronicAddress.Email("hallo@nordlicht.example"),
        },
        Buyer = new()
        {
            Name = "Hotel Strandhaus KG",
            Address = new("Dünenweg 1", "25946", "Norddorf", "DE"),
            ElectronicAddress = ElectronicAddress.Email("buchhaltung@strandhaus.example"),
        },
        Period = new(new(2026, 11, 2), new(2026, 12, 18)),
        Lines =
        [
            new("Neues Erscheinungsbild", 1, Unit.LumpSum, 4800.00m, Vat.Standard(0.19m)) { Description = "Logo, Farben, Schriften, Handbuch mit 24 Seiten" },
            new("Fotos von Haus und Strand", 2, Unit.Day, 950.00m, Vat.Standard(0.19m)) { Discounts = [Adjustment.Percent(0.10m, "Nachlass Nebensaison")] },
            new("Nutzungsrechte an 40 Fotos", 1, Unit.LumpSum, 1200.00m, Vat.Standard(0.07m)),
        ],
        Prepaid = 2500.00m,
        Payment = new() { DueDate = new(2027, 2, 4), Iban = "DE89 3704 0044 0532 0130 00", Bic = "COBADEFFXXX" },
    };

    public static void Create(string folder)
    {
        StudioDesign.Create(Invoice).Save(Path.Combine(folder, "own-invoice.pdf"));
        Console.WriteLine("own-invoice.pdf");
    }
}
