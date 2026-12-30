# Changes

What changed in each version of Folikon and Folikon.EInvoice. [Versions](docs/versions.md) says what can change at all.

## 1.1.0 (not published yet)

**XRechnung, the form in which German authorities want their invoices.** `invoice.SaveXRechnung("invoice.xml")` writes version 3.0 as
an XML file, from the same `Invoice` as the PDF. It names everything that is missing at once. `invoice.CheckXRechnung()` also warns
about a Leitweg-ID with a typing mistake, for example. The tests use the same validator as the federal portal. See
[Authorities in Germany](docs/guide/e-invoices.md#authorities-in-germany).

**Supporting documents.** `Invoice.SupportingDocuments` takes timesheets and other proof as PDF, picture or table. They are in the
data of an XRechnung and of a ZUGFeRD invoice, and also attached to the PDF, where people can open them.

**Direct debit and cards.** `Payment.DirectDebit` and `Payment.Card` say that you collect the money. The page then asks nobody for a
transfer, and the data say the same. An invoice that was already paid by card says so. See
[Direct debit and cards](docs/guide/e-invoices.md#direct-debit-and-cards).

Existing invoices stay the same.

## 1.0.0 (not published yet)

**Correction.** A credit note or a paid invoice can be a copy that still has `Payment.EarlyPayments`. Together with `Payment.Terms`,
this was an error, although nobody needs the discounts then, and the messages did not say how to solve it.

**If you copied the design in `examples/OwnInvoiceDesign`:** it asked for payment even if nothing was due any more. In
[StudioDesign.cs](examples/OwnInvoiceDesign/StudioDesign.cs), two places changed: the one that sets `payment`, and the heading above the
bank details. The ready-made design never had this mistake.

## 1.0.0-rc.2 (28 December 2026)

The last corrections that would break a promise after 1.0, because they turn something into an error. The API has the same
members as before.

**Mistakes show at once,** where they are made, and not when the document is saved:

- `null` where none is allowed is an error that names the value, for example for fonts in a `Theme`, keywords, column sizes and
  `MetadataSchema`. Until now, some of them were ignored or gave a `NullReferenceException` later.
- Decimals that are impossible and currencies that are none, in `AsMoney`, `AsNumber` and `AsPercent`.
- A cell can cover at most 1000 columns.

**Corrections**

- A line that is thicker than the page is an error when the document is saved, like everything else that has no room. It was
  drawn across the margin.
- A long table inside a cell of another table takes much less time: 0.2 instead of 6 seconds for 4000 rows.
- In SVG images, a curve that is in fact a straight line is written as a line. Preview and Safari on macOS gave thick ones
  strange ends.
- Files made by a pre-release say so: their producer is "Folikon 1.0.0-rc.2" instead of "Folikon 1.0.0".

## 1.0.0-rc.1 (28 December 2026)

The first version for everybody. The API is settled: it only changes before 1.0 if something in it turns out to be wrong.

**Folikon**

- Invoices, reports and letters as PDF/A-3a and PDF/UA-1, always.
- Paragraphs, headings, lists, links, columns, boxes, headers, footers and page numbers.
- Tables from lists of items or cell by cell, with totals, spans, repeated headers and rows that stay whole.
- Table of contents, bookmarks, sections with their own page size, backgrounds, attachments.
- PNG, JPEG and SVG images, also from chart libraries.
- Numbers, money and dates for 39 cultures. Text in all official languages of the EU, with a font that is included.
- Pages are written as soon as they are finished. A report with 34,000 rows needs about 4 seconds and 120 MB.
- Pure C# for .NET 10 without other packages. Works with trimming and Native AOT.

**Folikon.EInvoice**

- Electronic invoices and credit notes in Factur-X 1.10 / ZUGFeRD 2.6, profile EN 16931.
- Calculates all amounts and checks the rules before anything is written, also those for invoices in France since September 2026.
- A ready-made design in German, French and English, or your own layout. Also takes the data of another program.

If you have built an earlier state yourself, these parts have changed: `Table`, `Row`, `Section`, `ListBuilder.Item` and the methods of
`FreeTableBuilder` return their builder. `Diagnostic` and `InvoiceProblem` can no longer be created, and `Warn` takes a code and a
text. A row after the totals of a table is an error. A table of contents at the end lists what is before it.
