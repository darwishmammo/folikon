using Folikon.EInvoice;

namespace Folikon.Samples.Guide;

internal static class EInvoiceSample
{
    private static readonly Invoice Invoice = Create();

    private static Invoice Create()
    {
        var invoice = new Invoice
        {
            Number = "2026-117",
            Date = new(2026, 12, 28),
            Culture = "de-DE",
            Seller = new()
            {
                Name = "Muster Werkzeug GmbH",
                Address = new("Industriestraße 12", "50667", "Köln", "DE"),
                VatId = "DE123456789",
                ElectronicAddress = ElectronicAddress.Email("rechnung@muster.example"),
            },
            Buyer = new()
            {
                Name = "Schreinerei Groß & Söhne",
                Address = new("Lindenallee 8", "10115", "Berlin", "DE"),
                ElectronicAddress = ElectronicAddress.Email("buchhaltung@gross.example"),
            },
            DeliveryDate = new(2026, 12, 21),
            Lines =
            [
                new("Akku-Bohrschrauber BS 18", 2, Unit.Piece, 189.00m, Vat.Standard(0.19m)) { Discounts = [Adjustment.Percent(0.10m, "Rabatt")] },
                new("Beratung vor Ort", 1.5m, Unit.Hour, 80.00m, Vat.Standard(0.19m)),
            ],
            Payment = new() { DueDate = new(2027, 1, 27), Iban = "DE89 3704 0044 0532 0130 00" },
        };
        return invoice;
    }

    public static PdfDocument ReadyMade(string folder)
    {
        var invoice = Invoice;
        invoice.SavePdf(Path.Combine(folder, "invoice.pdf"), new InvoiceDesign { Accent = Color.FromHex("#0B6E4F"), Website = "www.muster.example" });
        return invoice.ToPdf(new InvoiceDesign { Accent = Color.FromHex("#0B6E4F"), Website = "www.muster.example", Created = new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero) });
    }

    public static PdfDocument OwnLayout(string folder)
    {
        var invoice = Invoice;
        var document = Pdf.Create(doc =>
        {
            doc.Title($"Rechnung {invoice.Number}").Culture("de-DE");
            doc.AttachInvoice(invoice);                      // checks the invoice and adds the data

            var totals = invoice.GetTotals();                // the amounts that are in the data
            doc.Paragraph($"{invoice.Seller.Name}, USt-IdNr. {invoice.Seller.VatId}");
            doc.Heading($"Rechnung {invoice.Number}");
            doc.Paragraph($"{invoice.Buyer.Name}\n{invoice.Buyer.Address.Line1}\n{invoice.Buyer.Address.PostalCode} {invoice.Buyer.Address.City}");
            doc.Paragraph($"Rechnungsdatum {doc.Format.Date(invoice.Date)}, geliefert am {doc.Format.Date(invoice.DeliveryDate!.Value)}");
            doc.Table(totals.Lines, t =>
            {
                t.Column("Leistung", x => x.Line.Name);
                t.Column("Menge", x => x.Line.Quantity).AsNumber();
                t.Column("Preis", x => x.Line.UnitPrice).AsMoney("EUR");
                t.Column("Rabatt", x => -x.Discounts.Sum(d => d.Amount)).AsMoney("EUR");
                t.Column("Betrag", x => x.Net).AsMoney("EUR");
                t.Subtotal("Netto", totals.Net);
                foreach (var vat in totals.VatAmounts) t.Subtotal($"USt. {doc.Format.Percent(vat.Vat.Rate)}", vat.Amount);
                t.Total("Gesamtbetrag", totals.Due);
            });
            doc.Paragraph($"Zahlbar bis {doc.Format.Date(invoice.Payment!.DueDate!.Value)} auf {invoice.Payment.Iban}");
        });
        document.Save(Path.Combine(folder, "own-invoice.pdf"));
        return document;
    }

    public static PdfDocument Collected(string folder)
    {
        var invoice = Invoice;
        var byDirectDebit = invoice with
        {
            Payment = new()
            {
                DueDate = new(2027, 1, 27),                  // the day on which you collect
                DirectDebit = new("M-10482-1", "DE98 ZZZ 0999 9999 999") { Iban = "DE89 3704 0044 0532 0130 00" },
            },
        };
        byDirectDebit.SavePdf(Path.Combine(folder, "direct-debit.pdf"));

        var paidByCard = invoice with { Prepaid = invoice.GetTotals().Gross, Payment = new() { Card = new("1234") } };

        var paidWithPayPal = invoice with { Prepaid = invoice.GetTotals().Gross, Payment = new() { Terms = "Bezahlt mit PayPal." } };
        paidWithPayPal.SavePdf(Path.Combine(folder, "paypal.pdf"));
        return paidByCard.ToPdf();
    }

    public static PdfDocument Authority(string folder)
    {
        var invoice = Invoice;
        Pdf.Create(doc => doc.Title("Stundenzettel").Culture("de-DE").Paragraph("1,5 Stunden")).Save(Path.Combine(folder, "stundenzettel.pdf"));

        var withProof = invoice with { SupportingDocuments = [SupportingDocument.FromFile(Path.Combine(folder, "stundenzettel.pdf"), "Stunden im Dezember")] };

        var forAuthority = invoice with
        {
            Seller = invoice.Seller with { ContactName = "Anna Muster", Phone = "+49 221 555 010", Email = "rechnung@muster.example" },
            Buyer = new()
            {
                Name = "Stadt Beispielhausen",
                Address = new("Rathausplatz 1", "12345", "Beispielhausen", "DE"),
                ElectronicAddress = ElectronicAddress.LeitwegId("04011000-1234512345-06"),
            },
            References = new() { Buyer = "04011000-1234512345-06" },
        };
        forAuthority.SaveXRechnung(Path.Combine(folder, "rechnung.xml"));
        return withProof.ToPdf();
    }

    public static void Check()
    {
        var invoice = Invoice;
        foreach (var problem in invoice.Check())
        {
            Console.WriteLine($"{(problem.IsWarning ? "Warning" : "Error")} {problem.Code}: {problem.Message}");
        }
    }

    public static PdfDocument OtherData(byte[] xml)
    {
        return Pdf.Create(doc =>
        {
            doc.Title("Invoice 2026-117").Culture("en-GB");
            doc.AttachInvoiceXml(xml);
            doc.Paragraph("Your own layout");
        });
    }
}
