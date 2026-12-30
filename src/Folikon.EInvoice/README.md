# Folikon.EInvoice

Electronic invoices for Europe in C#: a PDF that people can read, with the same invoice as data inside. The format is
Factur-X 1.10 / ZUGFeRD 2.6 in the profile EN 16931. For German authorities, the same invoice becomes an XRechnung 3.0.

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

Use the ready-made design in German, French or English, your own layout, or the data of another program. The
[guide](../../docs/guide/e-invoices.md) shows all three, and what Germany and France ask for.

## What it covers

- Invoices and credit notes, discounts and charges on lines and on the whole invoice, deposits, discounts for paying early.
- Transfers, SEPA direct debits and card payments.
- VAT at any rate, zero rate, exemptions, reverse charge, supplies within the EU, exports, and things outside the scope of VAT.
- What invoices between French companies need since September 2026: see `Invoice.France`.
- XRechnung 3.0 for German authorities, as an XML file: `invoice.SaveXRechnung(path)`.
- Supporting documents such as timesheets, inside the data and attached to the PDF.
- Archiving (PDF/A-3a) and accessibility (PDF/UA-1).

An invoice with one page takes about 10 ms on a desktop computer, and one with 300 lines about 40 ms. The tests check every kind of
invoice with [Mustang](https://www.mustangproject.org) and [veraPDF](https://verapdf.org), the French ones with the French rules as
well, and XRechnungen with the [validator of KoSIT](https://github.com/itplr-kosit/validator), which the federal portal also uses.

## What it does not cover yet

- Payments to somebody other than the seller (factoring), and accounts without an IBAN.
- Other types of invoices, such as corrected invoices and those for parts of a building project, and a rounding amount.
- Tax representatives, invoices written by the buyer, VAT in a second currency, Italian split payment, the taxes of the Canary Islands.
- Supporting documents in invoices between French companies.
- The ready-made design in other languages.
- XRechnung in the form UBL, or with more than one earlier invoice, and invoices for Peppol.
- Sending invoices to a platform or an authority.

An invoice that passes all checks has the right form. Whether the taxes in it are right is for you or your tax adviser to decide.
