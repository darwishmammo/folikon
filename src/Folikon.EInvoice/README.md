# Folikon.EInvoice

Electronic invoices for Europe in C#: a PDF that people can read, with the same invoice as data inside.
The format is Factur-X 1.10 / ZUGFeRD 2.6 in the profile EN 16931.

```csharp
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
```

Folikon calculates all amounts, checks the invoice before writing it, and says in plain words what is missing:

```
BR-CO-25: The invoice does not say when to pay. Set Payment.DueDate, or describe it in Payment.Terms.
```

## Three ways to use it

1. **The ready-made design:** `invoice.SavePdf(path, new InvoiceDesign { Logo = …, Accent = … })`, with texts in German,
   French and English.
2. **Your own layout:** `Pdf.Create(doc => { doc.AttachInvoice(invoice); … })`. `invoice.GetTotals()` gives you the amounts.
   Folikon cannot check what your layout shows. By law, it has to show the same as the data.
3. **Data from another program:** `doc.AttachInvoiceXml(xml)` for CII in any profile of Factur-X, or XRechnung. Folikon
   labels the data correctly, but does not check them.

## What it covers

- Invoices and credit notes, discounts and charges on lines and on the whole invoice, deposits, discounts for paying early.
- VAT at any rate, zero rate, exemptions, reverse charge, supplies within the EU, exports, and things outside the scope of VAT.
- What invoices between French companies need since September 2026: see `Invoice.France`. French credit notes and
  invoices that are already paid are covered as well.
- The PDF conforms to PDF/A-3a (archiving) and PDF/UA-1 (accessibility).
- On an ordinary desktop computer, a one-page invoice takes about 20 ms of one processor core, and one with 300 lines on
  13 pages about 140 ms.

The tests check every kind of invoice with [Mustang](https://www.mustangproject.org) and
[veraPDF](https://verapdf.org), and the French ones with the French rules as well.

## What it does not cover yet

Payments to somebody other than the seller (factoring), bank accounts without an IBAN, tax representatives, direct debit and cards, supporting documents
inside the data, invoices written by the buyer, VAT in a second currency, Italian split payment, the taxes of the Canary
Islands, texts in other languages, and formats without a PDF such as XRechnung as XML or Peppol. Sending invoices to a
platform or an authority is not part of it either.

**This is a preview.** The API can still change. An invoice that passes all checks has the right form; whether the taxes in
it are right is for you or your tax adviser to decide.
