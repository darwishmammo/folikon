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

## Supporting documents

Timesheets, delivery notes, photos and other proof belong to the invoice as well:

```csharp
var withProof = invoice with { SupportingDocuments = [SupportingDocument.FromFile("stundenzettel.pdf", "Stunden im Dezember")] };
```

They can be PDF, PNG, JPEG, CSV, XLSX or ODS, and nothing else. Folikon puts them into the data, which German rules demand,
and also attaches them to the PDF, where people can open them. The file therefore grows by about twice their size. The ready-made
design lists them below the notes. In your own layout, name them yourself.

## Direct debit and cards

If you collect the money yourself, say so. Otherwise, the buyer could transfer it as well and pay twice. For a SEPA direct debit, give the
reference of the mandate and your creditor identifier:

```csharp
var byDirectDebit = invoice with
{
    Payment = new()
    {
        DueDate = new(2027, 1, 27),                  // the day on which you collect
        DirectDebit = new("M-10482-1", "DE98 ZZZ 0999 9999 999") { Iban = "DE89 3704 0044 0532 0130 00" },
    },
};
```

The ready-made design then says "Wird abgebucht" instead of "Zu zahlen", and asks not to transfer anything. The buyer's software reads
the same from the data. `Iban` is the buyer's account. Only an XRechnung needs it, and in a PDF everybody can read it, so leave it out
if you do not want that.

This invoice is also the announcement that a direct debit needs. The buyer has to get it 14 days before the money is collected, unless you
agreed on another time. Folikon does not check this, and it does not collect the money: your bank or payment service does that.

For a card, use `Card` with the last 4 to 6 digits instead. Folikon refuses the whole number, which must never be on an invoice. In a web
shop, the card is usually charged before the invoice is written. Then the whole amount is prepaid, and the page says "Mit Karte bezahlt":

```csharp
var paidByCard = invoice with { Prepaid = invoice.GetTotals().Gross, Payment = new() { Card = new("1234") } };
```

There is nothing special for other ways of paying. Say it in your own words:

```csharp
var paidWithPayPal = invoice with { Prepaid = invoice.GetTotals().Gross, Payment = new() { Terms = "Bezahlt mit PayPal." } };
```

In your own layout, look at `invoice.Payment` and show how the money is paid. A page that asks for a transfer would be wrong here.

## Authorities in Germany

German authorities want an **XRechnung**: an XML file without a page. It comes from the same `Invoice`, with a few more details:

```csharp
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
forAuthority.SaveXRechnung("rechnung.xml");
```

The authority tells you its **Leitweg-ID**, usually with the order. It belongs in `References.Buyer`, and leads the invoice to the
right office. `Buyer.ElectronicAddress` says where the invoice is sent: that can be the same number, or an e-mail address. If
something is missing, `SaveXRechnung` names all of it at once and writes nothing. Call `CheckXRechnung()` first: it also warns about
things that are allowed but probably wrong, such as a Leitweg-ID with a typing mistake. Federal authorities also want their order
number (`References.Order`) and the supplier number that they gave you (`Seller.Number`), if there are any.

Folikon creates the file, and you send it. Three things go wrong easily, by the
[terms of the federal portal](https://xrechnung-bdr.de/edi/assets/ozg/de/Nutzungsbedingungen-OZG-RE.pdf):

- It takes only the XML file. A ZUGFeRD invoice, which is a PDF, is refused.
- An e-mail may have only this one attachment. With a PDF beside it, the portal deletes the e-mail.
- The file can have at most 15 MB, with the supporting documents inside, and at most 200 of them.

States and cities have portals and rules of their own. For your own records, save the same invoice as PDF with `SavePdf`. The program in
[examples/AuthorityInvoice](../../examples/AuthorityInvoice) does both, with a timesheet that Folikon makes as well.

Folikon writes version 3.0 of the standard in the form CII, which every authority has to accept. In this form, an XRechnung can name
only one earlier invoice.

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
EN 16931, and `BR-DE-15` is one of XRechnung. Those that begin with `FOL` are in the [list of messages](../messages.md). A correct
form does not mean that the taxes are right: that is for you or your tax adviser to decide.

## Germany

Companies in Germany must be able to receive electronic invoices from each other since 1 January 2025. Companies with a
turnover of more than 800,000 euros in 2026 must also send them from 1 January 2027, and all others from 1 January 2028. There
are exceptions, for example for small amounts. ZUGFeRD in the profile EN 16931, which Folikon writes, is one of the accepted
formats, and an XRechnung is another. German law also asks for the date of the delivery (`DeliveryDate` or `Period`), and Folikon
warns if it is missing.

## France

All companies in France must be able to receive electronic invoices since 1 September 2026. Large companies and those of
intermediate size (*ETI*) must also send them since that day, and small and medium-sized ones (*PME*) from 1 September
2027. These invoices need more details, which `Invoice.France`, `CompanyId.Siren(…)` and `ElectronicAddress.French(…)` hold.
Folikon names what is missing. They are not sent by e-mail, but through a platform that the state has approved. Folikon creates
the file; sending it is not part of it.

## What is not covered yet

See [the readme of the package](../../src/Folikon.EInvoice/README.md#what-it-does-not-cover-yet).
