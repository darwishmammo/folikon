# Electronic invoices

`Folikon.EInvoice` creates invoices that people can read and that software can import: a PDF with the same invoice as data
inside. The format is called ZUGFeRD in Germany and Factur-X in France, and both are the same.

```
dotnet add package Folikon.EInvoice --prerelease
```

```csharp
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
```

You never write an amount twice. Folikon calculates lines, VAT and totals by the rules of the European standard EN 16931,
and uses the same amounts on the page and in the data.

## The ready-made design

```csharp
invoice.SavePdf("invoice.pdf", new InvoiceDesign { Accent = Color.FromHex("#0B6E4F"), Website = "www.muster.example" });
```

<img src="../../tests/Folikon.Conformance.Tests/Approved/guide-e-invoices.png" alt="An invoice in German with two items, the amount to pay in large type, bank details and totals" width="420">

It has a logo, a colour, your font, and texts in German, French and English (`Culture`). It shows everything that is in the
data, which the format demands. The details of the sender are in the footer and once more below the totals, because screen readers
skip footers.

## Your own layout

```csharp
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
document.Save("own-invoice.pdf");
```

Use the amounts of `GetTotals()`, so that page and data agree. **Folikon cannot check what your layout shows.** The one above is
right for this invoice, but would hide an order number or the reason why there is no VAT. Then the invoice contradicts itself, and
that is your responsibility.

The design in [examples/OwnInvoiceDesign](../../examples/OwnInvoiceDesign) shows much more, and refuses an invoice with
something that it does not show. Its method `OnlyWhatIsShown` works for every layout, so take it over.

## Data from another program

```csharp
doc.AttachInvoiceXml(xml);
```

This takes CII data in any profile of Factur-X, or an XRechnung. Folikon labels them correctly, but does not check them.

## Checks

```csharp
foreach (var problem in invoice.Check())
{
    Console.WriteLine($"{(problem.IsWarning ? "Warning" : "Error")} {problem.Code}: {problem.Message}");
}
```

Saving does the same check and throws an `InvoiceException` with all errors at once. Codes such as `BR-CO-25` are the rules of
EN 16931. Those that begin with `FOL` are in the [list of messages](../messages.md). A correct form does not mean that the
taxes are right: that is for you or your tax adviser to decide.

## Germany

Companies in Germany must be able to receive electronic invoices from each other since 1 January 2025. Companies with a
turnover of more than 800,000 euros in 2026 must also send them from 1 January 2027, and all others from 1 January 2028. There
are exceptions, for example for small amounts. ZUGFeRD in the profile EN 16931, which Folikon writes, is one of the accepted
formats. German law also asks for the date of the delivery (`DeliveryDate` or `Period`), and Folikon warns if it is missing.

## France

All companies in France must be able to receive electronic invoices since 1 September 2026. Large companies and those of
intermediate size (*ETI*) must also send them since that day, and small and medium-sized ones (*PME*) from 1 September
2027. These invoices need more details, which `Invoice.France`, `CompanyId.Siren(…)` and `ElectronicAddress.French(…)` hold.
Folikon names what is missing. They are not sent by e-mail, but through a platform that the state has approved. Folikon creates
the file; sending it is not part of it.

## What is not covered yet

See [the readme of the package](../../src/Folikon.EInvoice/README.md#what-it-does-not-cover-yet).
