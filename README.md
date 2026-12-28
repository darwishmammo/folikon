# Folikon

A .NET library for creating invoices and reports as PDF files that are correct, archivable and
accessible by default.

> **Status: in development.** Folikon creates complete invoices, and reports with contents, charts and landscape pages.
> The second package, [Folikon.EInvoice](src/Folikon.EInvoice/README.md), makes electronic invoices
> (Factur-X 1.10 / ZUGFeRD 2.6). Neither is published yet, and the API can still change.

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

## Electronic invoices

With Folikon.EInvoice, you describe an invoice once. Folikon calculates the amounts, checks it by the rules of EN 16931, and
writes a PDF with the matching data inside, in this design or in your own:

<img src="tests/Folikon.Conformance.Tests/Approved/einvoice-de-page-1.png" alt="A German invoice with logo, the amount to pay and the due date in large type, seven items, bank details and totals" width="500">

How it works is in [its own readme](src/Folikon.EInvoice/README.md).

## Reports

A contents page, bookmarks, lists, links, charts and landscape pages need a few lines:

```csharp
Pdf.Create(doc =>
{
    doc.Title("Umsatzbericht 2026").Culture("de-DE");
    doc.FirstPageBackground(ImageSource.FromFile(cover));             // an SVG or a PNG
    doc.Footer(f => f.PageNumbers("Seite {0} von {1}"));

    doc.Heading("Inhalt");
    doc.TableOfContents(levels: 2);                                   // page numbers, dots, links
    doc.PageBreak();

    doc.Heading("Umsatz nach Region").Anchor("regionen");             // headings become bookmarks by themselves
    doc.Image(chart, alt: "Umsatz je Region, Süd führt mit 41 %");
    doc.List(l =>
    {
        l.Item("Süd wächst weiter.");
        l.Item(i => { i.Paragraph("Nord verliert:"); i.NumberedList(n => { n.Item("Lieferzeiten"); n.Item("Preise"); }); });
    });
    doc.Paragraph(p => p.Text("Quelle: ").Text("Statistisches Amt").Link("https://www.example.org/")
        .Text(", Details in ").Text("Anhang A").LinkTo("anhang").Text("."));

    doc.Section(s =>
    {
        s.Page(PageSize.A4.Landscape()).Margins(12.Mm);
        s.Heading("Anhang A").Anchor("anhang");
        s.Table(rows, t =>
        {
            t.Column("Monat", x => x.Month);
            t.Column("Süd", x => x.South).AsMoney("EUR");
            t.Column("Nord", x => x.North).AsMoney("EUR");
        });
    });
    doc.Heading("Ausblick");                                          // portrait again
}).Save(path);
```

A report of 52 pages is in [ReportSample.cs](tests/Samples/ReportSample.cs). These are its cover, its contents and a page with a chart:

<img src="tests/Folikon.Conformance.Tests/Approved/report-page-1.png" alt="The cover of a sales report with a blue area, bars and a rising line" width="240"> <img src="tests/Folikon.Conformance.Tests/Approved/report-page-2.png" alt="A table of contents with three levels, dots and page numbers" width="240"> <img src="tests/Folikon.Conformance.Tests/Approved/report-page-4.png" alt="A summary with key figures, a list with links and a line chart" width="240">

## What works today

- Every document conforms to **PDF/A-3a** (archiving) and **PDF/UA-1** (accessibility), checked with
  [veraPDF](https://verapdf.org). What would break them, such as a skipped heading level, is refused with
  an error that says how to fix it.
- Paragraphs, headings, columns, boxes, images (PNG, JPEG and SVG), headers, footers and page numbers.
- A table of contents with the right page numbers, and bookmarks from the headings.
- Lists with bullets and numbers, also inside each other. Links to websites, and to places in the document.
- Sections with their own page size, margins, headers and footers, and pictures behind the pages.
- Tables that repeat their header, keep rows whole and totals with the last row, and never divide an amount.
- Attachments, and metadata of other standards.
- Numbers, money and dates for 39 European and American cultures, independent of the computer's settings.
- Long documents need little memory: each page is sent when it is finished.
- Text in all 24 official EU languages: Latin, Greek and Cyrillic, with kerning, ligatures and
  accents that match [HarfBuzz](https://harfbuzz.github.io).
- TrueType and OpenType fonts, embedded with only the characters that are used. Noto Sans is built in, and fonts of the
  computer can be used by name.
- **SVG** as chart libraries and drawing programs write it: all shapes, style sheets, transformations, gradients,
  clipping, transparency, text and images inside. Of 917 test files of [resvg](https://github.com/linebender/resvg), all
  but the [listed exceptions](tests/Folikon.Conformance.Tests/SvgTests.cs) look the same. Text in SVG has the font of the
  document, so charts match the text around them. Nothing is ever loaded from other files or websites.
- Damaged fonts and SVG files, and those built to overload a server, give an error within a few seconds.
- Pure C# without native files or other packages. Works with trimming and Native AOT.
- The same input gives the same file, byte for byte, on Windows, Debian and Alpine Linux, on Intel and ARM processors
  (with the .NET builds from Microsoft).

## Known gaps

- In SVG, these parts are left out, each with a warning: filters, masks, patterns, markers such as arrowheads, repeating
  gradients, text on a path, underlined and vertical text, blend modes, animation, and HTML inside the picture. Of style
  sheets, selectors for attributes and states are not understood, and neither are colours such as `oklch(…)` or names
  that a website defines, such as `var(--accent)`.
- Links in headers and footers are plain text, because screen readers skip these places.
- An error on a later page leaves a stream with the pages before it. Files are only replaced if all went well.
- Variable fonts use their default style, without the letter forms that depend on the style.

## Build and test

You need the .NET 10 SDK, and Docker for the last two commands.

```
dotnet build
dotnet test --project tests/Folikon.Core.Tests          # also Folikon.Layout.Tests, Folikon.Tests, Folikon.EInvoice.Tests
pwsh eng/check-package.ps1                              # the packages in a new project
dotnet test --project tests/Folikon.Conformance.Tests   # veraPDF, Mustang and approved pictures
pwsh eng/check-platforms.ps1                            # same files everywhere, Native AOT
```

To use local programs instead of Docker, set `FOLIKON_VERAPDF` to the command of veraPDF, and `FOLIKON_JAVA` to Java 17 or
later. The tests download Mustang once, to `artifacts/tools`.

## Documents

- [Design of version 1](docs/superpowers/specs/2026-12-27-folikon-v1-design.md)
- Plans for [stage 1](docs/superpowers/plans/2026-12-27-stage-1-foundation.md),
  [stage 2](docs/superpowers/plans/2026-12-27-stage-2-layout.md),
  [stage 3](docs/superpowers/plans/2026-12-27-stage-3-einvoices.md) and
  [stage 4](docs/superpowers/plans/2026-12-28-stage-4-reports.md)

## Licence

[MIT](LICENSE). Folikon includes fonts and data from others; see
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
