using Folikon;
using Folikon.EInvoice;

namespace Examples;

/// <summary>An invoice to a German city: an XRechnung with a timesheet inside. The companies are made up.</summary>
public static class AuthorityInvoiceExample
{
    // The city names this number in its order. It leads the invoice to the right office. This one is from the official documentation.
    private const string LeitwegId = "04011000-1234512345-06";

    private static readonly (DateOnly Day, string Work, decimal Hours)[] Work =
    [
        (new(2027, 1, 11), "Treppenhaus: abkleben, spachteln, schleifen", 7.5m),
        (new(2027, 1, 12), "Treppenhaus: grundieren, erster Anstrich", 8m),
        (new(2027, 1, 13), "Treppenhaus: zweiter Anstrich, aufräumen", 6.25m),
    ];

    public static void Create(string folder)
    {
        var date = new DateOnly(2027, 1, 18);
        var invoice = new Invoice
        {
            Number = "R-2027-0017",
            Date = date,
            Culture = "de-DE",
            Seller = new()
            {
                Name = "Malerbetrieb Farbenfroh GmbH",
                Address = new("Werkhof 7", "28195", "Bremen", "DE"),
                VatId = "DE123456789",
                // Authorities want to know whom they can ask.
                ContactName = "Jo Farbenfroh",
                Phone = "+49 421 555 010",
                Email = "rechnung@farbenfroh.example",
                ElectronicAddress = ElectronicAddress.Email("rechnung@farbenfroh.example"),
            },
            Buyer = new()
            {
                Name = "Stadt Beispielhausen, Hochbauamt",
                Address = new("Rathausplatz 1", "12345", "Beispielhausen", "DE"),
                ElectronicAddress = ElectronicAddress.LeitwegId(LeitwegId),
            },
            References = new() { Buyer = LeitwegId, Order = "HBA-2026-311" },
            Period = new(Work[0].Day, Work[^1].Day),
            Lines =
            [
                new("Malerarbeiten im Rathaus", Work.Sum(w => w.Hours), Unit.Hour, 52.00m, Vat.Standard(0.19m)) { Description = "nach Stundenzettel" },
                new("Dispersionsfarbe, weiß", 30, Unit.Litre, 6.90m, Vat.Standard(0.19m)),
            ],
            Payment = new()
            {
                DueDate = date.AddDays(30),
                // In an XRechnung, these also become lines that programs understand.
                EarlyPayments = [new(date.AddDays(7), 0.03m), new(date.AddDays(14), 0.02m)],
                Iban = "DE89 3704 0044 0532 0130 00",
            },
            // Usually a file: SupportingDocument.FromFile("stundenzettel.pdf", "Stunden im Januar")
            SupportingDocuments = [new("stundenzettel.pdf", CreateTimesheet(), "Stunden im Januar")],
        };

        // The same rules are checked again when the file is saved. Checking first shows warnings as well, and all at once.
        foreach (var problem in invoice.CheckXRechnung()) Console.WriteLine($"{(problem.IsWarning ? "Warning" : "Error")} {problem.Code}: {problem.Message}");

        // This file is the invoice. Upload it to the portal of the authority, or send it alone by e-mail.
        invoice.SaveXRechnung(Path.Combine(folder, "authority-invoice.xml"));
        // This one is for your own records, because nobody likes to read XML.
        invoice.SavePdf(Path.Combine(folder, "authority-invoice.pdf"));
        Console.WriteLine($"authority-invoice.xml: {Formats.For(invoice.Culture).Money(invoice.GetTotals().Due, invoice.Currency)}");
    }

    private static byte[] CreateTimesheet() => Pdf.Create(doc =>
    {
        doc.Title("Stundenzettel").Culture("de-DE");
        doc.Heading("Stundenzettel");
        doc.Paragraph("Malerarbeiten im Rathaus Beispielhausen, Auftrag HBA-2026-311");
        doc.Table(Work, t =>
        {
            t.Column("Tag", x => doc.Format.Date(x.Day));
            t.Column("Arbeit", x => x.Work);
            t.Column("Stunden", x => x.Hours).AsNumber(2);
            t.Total("Summe", Work.Sum(w => w.Hours));
        });
    }).ToArray();
}
