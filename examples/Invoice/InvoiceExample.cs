using System.Text;
using Folikon;
using Folikon.EInvoice;

namespace Examples;

/// <summary>An electronic invoice in the ready-made design. All companies are made up.</summary>
public static class InvoiceExample
{
    // Usually a file: ImageSource.FromFile("logo.svg")
    private static readonly ImageSource Logo = ImageSource.FromBytes(Encoding.UTF8.GetBytes("""
        <svg viewBox="0 0 140 40" xmlns="http://www.w3.org/2000/svg">
          <path d="M4 14h26v10a10 10 0 0 1-10 10h-6a10 10 0 0 1-10-10z M30 17h4a5 5 0 0 1 0 10h-5" fill="none" stroke="#7A3E1D" stroke-width="3"/>
          <path d="M12 4v5 M20 2v7" stroke="#C98B5E" stroke-width="3" stroke-linecap="round"/>
          <text x="48" y="28" font-size="17" font-weight="700" fill="#7A3E1D">Lindenhof</text>
        </svg>
        """), "logo.svg");

    public static void Create(string folder)
    {
        var date = new DateOnly(2027, 1, 11);
        var invoice = new Invoice
        {
            Number = "R-2027-0042",
            Date = date,
            Culture = "de-DE",
            Seller = new()
            {
                Name = "Kaffeerösterei Lindenhof GmbH",
                Address = new("Mühlenweg 3", "79098", "Freiburg", "DE"),
                VatId = "DE123456789",
                Email = "rechnung@lindenhof.example",
                Phone = "+49 761 555 010",
                ElectronicAddress = ElectronicAddress.Email("rechnung@lindenhof.example"),
                LegalInformation = "Amtsgericht Freiburg HRB 00000, Geschäftsführung: Mara Lindner",
            },
            Buyer = new()
            {
                Name = "Gasthaus Zur Brücke",
                Address = new("Uferstraße 18", "79102", "Freiburg", "DE"),
                Number = "K-1180",
                ElectronicAddress = ElectronicAddress.Email("post@bruecke.example"),
            },
            DeliveryDate = date.AddDays(-3),
            References = new() { Order = "B-771" },
            Lines =
            [
                // The food rate for the beans, the normal rate for the rest. Folikon adds up both and shows them.
                new("Espresso „Uferlos“, ganze Bohne", 24, Unit.Kilogram, 19.80m, Vat.Standard(0.07m)) { Discounts = [Adjustment.Percent(0.05m, "Mengenrabatt")] },
                new("Filterkaffee „Mühlenweg“, gemahlen", 6, Unit.Kilogram, 17.40m, Vat.Standard(0.07m)),
                new("Wartung der Siebträgermaschine", 1.5m, Unit.Hour, 74.00m, Vat.Standard(0.19m)) { Description = "Dichtungen getauscht, entkalkt, Druck geprüft" },
            ],
            Payment = new()
            {
                DueDate = date.AddDays(30),
                Iban = "DE89 3704 0044 0532 0130 00",
                EarlyPayments = [new(date.AddDays(10), 0.02m)],
            },
        };

        // The same rules are checked again when the file is saved. Checking first shows warnings as well, and all at once.
        foreach (var problem in invoice.Check()) Console.WriteLine($"{(problem.IsWarning ? "Warning" : "Error")} {problem.Code}: {problem.Message}");

        invoice.SavePdf(Path.Combine(folder, "invoice.pdf"), new InvoiceDesign { Logo = Logo, Accent = Color.FromHex("#7A3E1D"), Website = "www.lindenhof.example" });
        Console.WriteLine($"invoice.pdf: {Formats.For(invoice.Culture).Money(invoice.GetTotals().Due, invoice.Currency)}");
    }
}
