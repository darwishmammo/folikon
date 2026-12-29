# XRechnung: design

Date: 29 December 2026
Status: approved by the owner on 29 December 2026, and built on the same day. It waits on the branch `feature/xrechnung` for version 1.1.0. [What the review changed](#what-the-review-changed) is at the end.

## What we are building, and why

Folikon writes an invoice as **XRechnung**, the form in which German authorities want their invoices: one XML file without a page.
It comes from the same `Invoice` object as the PDF. Nobody describes an invoice twice.

**Who it is for:** developers whose company sells to authorities in Germany, such as a trade business that works for a city. Today
Folikon gives them only a ZUGFeRD PDF, which the federal portal refuses: it takes [an XML file only](https://xrechnung-bdr.de/edi/assets/ozg/de/Nutzungsbedingungen-OZG-RE.pdf).

**It works if** a developer who already has an `Invoice` needs one more line of code, and the authority's software accepts the file the
first time.

### Decided by the owner

- XRechnung is the next feature after version 1.0 (29 December 2026).
- It is written in the form **CII** only. UBL, the other form, can come later.

Everything else here is a proposal. The ones most worth checking are under [Proposals to check](#proposals-to-check).

## What it looks like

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
        ContactName = "Anna Muster", Phone = "+49 221 555 010", Email = "rechnung@muster.example",
        ElectronicAddress = ElectronicAddress.Email("rechnung@muster.example"),
    },
    Buyer = new()
    {
        Name = "Stadt Beispielhausen",
        Address = new("Rathausplatz 1", "12345", "Beispielhausen", "DE"),
        ElectronicAddress = ElectronicAddress.LeitwegId("04011000-1234512345-06"),   // new
    },
    References = new() { Buyer = "04011000-1234512345-06" },                          // the authority names this number
    DeliveryDate = new(2026, 12, 21),
    Lines = [new("Beratung vor Ort", 12, Unit.Hour, 80.00m, Vat.Standard(0.19m))],
    Payment = new() { DueDate = new(2027, 1, 27), EarlyPayments = [new(new(2027, 1, 7), 0.02m)], Iban = "DE89 3704 0044 0532 0130 00" },
    SupportingDocuments = [SupportingDocument.FromFile("stundenzettel.pdf", "Stunden im Dezember")],   // new
};

invoice.SaveXRechnung("rechnung.xml");                                                // new
```

If something is missing, nothing is written, and one message names all of it, as it does today:

```
BR-DE-6: The seller has no phone number, which every XRechnung needs. Set Seller.Phone.
BR-DE-15: The buyer's reference is missing. Set References.Buyer to the number that the authority gave you, usually a "Leitweg-ID".
```

### New members

| Member | What it does |
|---|---|
| `byte[] Invoice.ToXRechnung()` | Checks, and returns the file. |
| `void Invoice.SaveXRechnung(string path)` | Checks, and saves the file. An existing file is only replaced if there is no error. |
| `IReadOnlyList<InvoiceProblem> Invoice.CheckXRechnung()` | Everything that `Check()` finds, and what XRechnung asks for in addition. |
| `IReadOnlyList<SupportingDocument> Invoice.SupportingDocuments` | Timesheets and other proof (BG-24). Empty by default. |
| `SupportingDocument(string fileName, byte[] content, string? description = null)` and `SupportingDocument.FromFile(string path, string? description = null)` | One of them: a sealed class like `Attachment`, which keeps a copy of the content. |
| `ElectronicAddress.LeitwegId(string id)` | An address with the scheme `0204`, the one for Leitweg-IDs. |

`Check()`, `ToXml()` and the PDF keep their meaning. An invoice that is fine for ZUGFeRD today stays fine.

## What is different from the ZUGFeRD data

The same writer writes both. These points were tried on 28 and 29 December with the official validator, and on 203 test invoices:

| Point | In an XRechnung |
|---|---|
| Label | `urn:cen.eu:en16931:2017#compliant#urn:xeinkauf.de:kosit:xrechnung_3.0`, and the process `urn:fdc:peppol.eu:2017:poacc:billing:01:1.0`. |
| Early payment | After the readable sentence, one line for each discount: `#SKONTO#TAGE=10#PROZENT=2.00#`, each with a line break at its end. The days count from the date of the invoice. |
| How to pay | Always there. Without an IBAN, for credit notes and for invoices that are already paid, it is code `1`, "not defined". |
| Things outside the scope of VAT | The sum of the VAT category states the rate 0. ZUGFeRD data have no rate there. |
| Version of CII | D16B, which is older than the one of ZUGFeRD. The only difference that affects us: just one earlier invoice can be named. |

## What is checked

These are errors, because the validator refuses the file or the specification forbids it. The codes are the official ones.

| Code | What is wrong |
|---|---|
| BR-DE-5, 6, 7 | The seller's contact, phone number or e-mail address is missing. |
| BR-DE-3, 4, 8, 9, 10, 11 | City or postal code is missing: seller, buyer, place of delivery. |
| BR-DE-15 | `References.Buyer` is missing. |
| PEPPOL-EN16931-R010, R020 | The electronic address of buyer or seller is missing. |
| BR-DE-18 | `Payment.Terms` contains a `#` that is not part of a correct Skonto line; or an early payment ends before the date of the invoice, or has a percentage with more than two decimals. |
| PEPPOL-EN16931-R110, R111 | The period of a line is not within the period of the invoice. |
| PEPPOL-EN16931-R040 | A percentage in a currency without decimals, such as yen: the rounded amount differs too much. The message says to give the amount instead. |

The validator does not name these clearly, so they get codes of Folikon, starting with FOL123:

- More than one entry in `PrecedingInvoices`. The message suggests naming the others in `Notes`.
- `Invoice.France` is set. It is for invoices between French companies.

Warnings:

- BR-DE-27, BR-DE-28: the phone number has fewer than three digits, or the e-mail address does not look like one.
- `References.Buyer` begins like a Leitweg-ID, or the buyer's electronic address is one, but its check digits are wrong. This finds
  typing mistakes that would send the invoice to nobody. It stays a warning, because authorities and companies may use other numbers.
- An amount is due, but there is neither an IBAN nor a text in `Payment.Terms`.
- The supporting documents make the file larger than 15 MB, the limit of the federal portal.

## Supporting documents

- **Types:** PDF, PNG, JPEG, CSV, XLSX and ODS, recognised by the ending of the file name. The standard allows no others. Another type, an
  empty file or a missing name is an error at once, where the document is created.
- **Names** must differ, and capital letters do not count (BR-DE-22). `Check()` reports this.
- **The number of the document** (BT-122) is its file name, as in the official examples.
- **They are in the ZUGFeRD data too.** Germany demands this: proof that is only attached to the PDF is
  [not enough](https://easyfirma.net/wp-content/uploads/2024/12/1.-FACTUR-X-1.07.2-DE.pdf) (rule BR-FX-DE-01 of Factur-X since 1.07.2).
- **People can open them.** The ready-made design names them below the notes, and `AttachInvoice` also attaches them to the PDF. The
  file grows by about twice their size.
- **Not with `Invoice.France`.** French rules allow only fixed words as the description. Folikon reports an error instead of writing
  a file that the platform refuses.

## Approaches

| | A. CII only (chosen) | B. CII and UBL | C. A PDF with XRechnung inside |
|---|---|---|---|
| For | Small, because it extends the writer that exists. Every authority has to accept it. | Also a step towards Peppol, for Belgium and others. Can name several earlier invoices. | Readable without a program |
| Against | Only one earlier invoice | A second writer with its own tests, and twice the work for version 4.0 of the standard | The federal portal refuses it |

The owner chose A on 29 December 2026. C is already possible with your own layout: `doc.AttachInvoiceXml(invoice.ToXRechnung())`.

**How the code asks for it.** A method of its own was chosen over a property such as `Invoice.Format`. The same invoice is often needed
twice, as XRechnung for the authority and as PDF for one's own records, and a property would have to be changed in between.

## Not part of this

- UBL and Peppol BIS Billing.
- Sending: portal, e-mail, Peppol. The guide says what to watch out for, for example that the federal portal deletes e-mails with more than
  one attachment, so a PDF must not be sent along.
- XRechnung 4.0, which is expected in spring 2027; version 3.0 stays valid until at least 31 July 2027. `EarlyPayments` is already structured
  data, so the new form of Skonto will need no change in anyone's code. When both versions are valid, a second method lets people choose.
- Reading, checking or showing XRechnungen of others.
- Links to documents instead of the documents (BT-124), and what the package does not cover today, such as direct debit.

## What would make this a failure

- Folikon accepts an invoice, and the portal refuses it.
- A message with only a rule number, so that the developer has to read the German specification.
- A supporting document that is silently missing.
- Changes in the ZUGFeRD files of people who do not use anything of this.

## How we prove it works

1. **The official validator** of KoSIT (1.6.3) with the rules of 31 August 2026 joins the conformance tests. The federal portal
   uses the same tool. It is downloaded once, compared with its SHA-256, and runs in the same Java container as Mustang. It needs about 10 seconds
   for 20 files.
2. **It accepts** a typical invoice to an authority, a credit note, one with everything that the package can do, and 200 random invoices.
   The validator may only add the remarks CII-SR-475 and CII-SR-476 for several supporting documents: KoSIT itself calls them
   [a mistake in the European rules](https://github.com/ConnectingEurope/eInvoicing-EN16931/issues/508).
3. **It refuses the same mistakes as Folikon.** For each error above that has an official code, a file is written without our checks, and the
   validator has to report the same code.
4. **ZUGFeRD files with supporting documents** pass Mustang, with the same two remarks, and veraPDF, and everything in the data is on the page.
5. **Existing files do not change:** the ZUGFeRD data of 2,000 random invoices are byte for byte the same before and after.
6. **The same bytes on every system:** an XRechnung joins the files that are compared on Windows, Linux, macOS and with Native AOT.

## Documentation and release

- The guide to electronic invoices gets a section "Authorities in Germany". The readme of the package and the list of messages follow.
- An example in `examples/`: an invoice to a city, with a timesheet inside.
- It is released as **1.1.0, after 1.0.0**, from the branch `feature/xrechnung`. Version 1.0 does not wait for it.

## Proposals to check

1. **Supporting documents are part of it.** They are the largest part of the work. Without them, everybody who has to add proof would
   still need another program.
2. **They are also attached to the PDF,** although that doubles their size, because otherwise people could not open them.
3. **`ToXRechnung()` writes one version of the standard:** 3.0 now.
4. **Release as 1.1.0 after 1.0.0,** not as part of 1.0.

## What the review changed

A fresh reviewer compared 1,052 unusual invoices with the official validator. This differs from the design above:

- **Discounts for paying early** are possible in every language and beside own terms, because their lines need no words. In a PDF, both
  stay errors. Copies that became a credit note, or that are paid, can keep their discounts: nobody needs them then.
- **Codes that the validator does not know yet** get a warning (FOL129), such as the country South Sudan. The lists of the European
  standard are newer than its rules. A test compares both, so an update of the validator shows which warnings can go.
- **The limits of the federal portal** also count the lines of the invoice, and more than 200 supporting documents.
- **An old file stays** until the new one is complete, as with a PDF.
