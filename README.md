# Folikon

A .NET library for creating invoices and reports as PDF files that are correct, archivable and
accessible by default.

> **Status: in development.** Folikon can create complete invoices with text, tables and images. It is
> not published yet, and the API can still change. E-invoices (Factur-X / ZUGFeRD) come next.

```csharp
Pdf.Create(doc =>
{
    doc.Title("Rechnung 2026-117");
    doc.Culture("de-DE");
    doc.Footer(f => f.PageNumbers("Seite {0} von {1}"));

    doc.Paragraph("Kunde GmbH\nHauptstraße 1\n10115 Berlin");
    doc.Heading("Rechnung 2026-117");
    doc.Table(lines, t =>
    {
        t.Column("Leistung", x => x.Text);
        t.Column("Menge", x => x.Quantity).AsNumber(decimals: 2);
        t.Column("Betrag", x => x.Total).AsMoney("EUR");
        t.Total("Gesamtbetrag", lines.Sum(x => x.Total));
    });
    doc.Paragraph(p => p.Text("Zahlbar bis ").Text(doc.Format.LongDate(due)).Bold());
}).Save(path);
```

A larger example is in [InvoiceSample.cs](tests/Samples/InvoiceSample.cs). It creates this page:

<img src="tests/Folikon.Conformance.Tests/Approved/invoice-de-5-page-1.png" alt="An invoice with logo, address, a table of five items with tax and total, payment terms, and a footer" width="500">

## What works today

- Every document conforms to **PDF/A-3a** (archiving) and **PDF/UA-1** (accessibility), checked with
  [veraPDF](https://verapdf.org). What would break them, such as a skipped heading level, is refused with
  an error that says how to fix it.
- Paragraphs, headings, columns, boxes, images (PNG and JPEG), headers, footers and page numbers.
- Tables that repeat their header, keep rows whole and totals with the last row, and never divide an amount.
- Numbers, money and dates for 39 European and American cultures, independent of the computer's settings.
- Long documents need little memory: each page is sent when it is finished.
- Text in all 24 official EU languages: Latin, Greek and Cyrillic, with kerning, ligatures and
  accents that match [HarfBuzz](https://harfbuzz.github.io).
- TrueType and OpenType fonts, embedded with only the characters that are used. Noto Sans is built in.
- Damaged fonts, and fonts built to overload a server, give an error within a moment.
- Pure C# without native files or other packages. Works with trimming and Native AOT.
- The same input gives the same file, byte for byte, on Windows, Debian and Alpine Linux, on Intel and ARM processors
  (with the .NET builds from Microsoft).

## Known gaps

- Lists, links, a table of contents, SVG and pages of different sizes are planned.
- An error on a later page leaves a stream with the pages before it. Files are only replaced if all went well.
- Variable fonts use their default style, without the letter forms that depend on the style.

## Build and test

You need the .NET 10 SDK, and Docker for the last two commands.

```
dotnet build
dotnet test --project tests/Folikon.Core.Tests          # also Folikon.Layout.Tests and Folikon.Tests
pwsh eng/check-package.ps1                              # the package in a new project
dotnet test --project tests/Folikon.Conformance.Tests   # veraPDF and approved pictures
pwsh eng/check-platforms.ps1                            # same files everywhere, Native AOT
```

To use a local veraPDF instead of Docker, set `FOLIKON_VERAPDF` to its command.

## Documents

- [Design of version 1](docs/superpowers/specs/2026-12-27-folikon-v1-design.md)
- [Plan for stage 1](docs/superpowers/plans/2026-12-27-stage-1-foundation.md) and
  [stage 2](docs/superpowers/plans/2026-12-27-stage-2-layout.md)

## Licence

[MIT](LICENSE). Folikon includes fonts and data from others; see
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
