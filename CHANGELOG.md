# Changes

What changed in each version of Folikon and Folikon.EInvoice. [Versions](docs/versions.md) says what can change at all.

## Next version (not published yet)

- Files made by a pre-release say so: their producer is "Folikon 1.0.0-rc.2" instead of "Folikon 1.0.0", for example.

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
