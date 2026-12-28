# Folikon

A .NET library that creates invoices and reports as PDF files. Every file is correct, archivable and accessible, without any
setting.

```csharp
var items = new[] { new Item("Oak table, 180 cm", 1, 890m), new Item("Oak chair", 6, 145.50m) };
var validUntil = new DateOnly(2027, 1, 31);

var document = Pdf.Create(doc =>
{
    doc.Title("Quote 2026-042").Culture("en-GB");
    doc.Footer(f => f.PageNumbers("Page {0} of {1}"));

    doc.Heading("Quote 2026-042");
    doc.Paragraph("Dear Ms Jones,\nthank you for your interest. We can offer you:");
    doc.Table(items, t =>
    {
        t.Column("Item", x => x.Name);
        t.Column("Quantity", x => x.Quantity).AsNumber();
        t.Column("Price", x => x.Price).AsMoney("GBP");
        t.Column("Amount", x => x.Amount).AsMoney("GBP");
        t.Total("Total", items.Sum(x => x.Amount));
    });
    doc.Paragraph(p => p.Text("This offer is valid until ").Text(doc.Format.LongDate(validUntil)).Bold().Text("."));
});
document.Save("quote.pdf");
```

<img src="tests/Folikon.Conformance.Tests/Approved/guide-getting-started.png" alt="A quote with a heading, a greeting, a table with two items and a total, and a sentence with a date in bold" width="420">

> **Status:** version 1.0 is being prepared. Nothing is published yet.

## Install

```
dotnet add package Folikon             # invoices, reports, letters
dotnet add package Folikon.EInvoice    # adds Factur-X and ZUGFeRD
```

You need .NET 10 and nothing else: no native files, no browser, no fonts. Folikon is free, also in commercial programs
([MIT](LICENSE)).

## What you can rely on

- **Standards.** Every document conforms to PDF/A-3a (archiving) and PDF/UA-1 (accessibility), checked with
  [veraPDF](https://verapdf.org). What would break them is an error that says how to fix it.
- **The same file everywhere.** The same input gives the same bytes on Windows, Debian and Alpine Linux, on Intel and ARM
  processors, whatever language the computer has.
- **Correct amounts.** Numbers, money and dates follow the culture that you name, for 39 cultures. An amount is never
  divided at the end of a line, and totals stay with the last row.
- **Every official language of the EU,** with a font that is included.
- **Speed.** An invoice takes about 5 ms, and a report with 34,000 rows about 4 seconds and 120 MB of memory. See
  [Speed](docs/speed.md).
- **Servers.** It works with threads, trimming and Native AOT. It never opens a file or website that an image asks for, and
  damaged files give an error within seconds.

## What you can make

**Electronic invoices.** Describe an invoice once. Folikon calculates the amounts, checks it by the rules of EN 16931, and
writes a PDF with the matching data inside, in this design or in your own:

<img src="tests/Folikon.Conformance.Tests/Approved/einvoice-de-page-1.png" alt="A German invoice with logo, the amount to pay and the due date in large type, seven items, bank details and totals" width="420">

**Reports** with a cover, contents, bookmarks, links, lists, charts and landscape pages:

<img src="tests/Folikon.Conformance.Tests/Approved/report-page-1.png" alt="The cover of a sales report with a blue area, bars and a rising line" width="240"> <img src="tests/Folikon.Conformance.Tests/Approved/report-page-2.png" alt="A table of contents with three levels, dots and page numbers" width="240"> <img src="tests/Folikon.Conformance.Tests/Approved/report-page-4.png" alt="A summary with key figures, a list with links and a line chart" width="240">

## Guide

Start with [Getting started](docs/guide/getting-started.md). Then read what you need:

[Text](docs/guide/text.md) · [Tables](docs/guide/tables.md) · [Pages](docs/guide/pages.md) ·
[Images and charts](docs/guide/images.md) · [Fonts](docs/guide/fonts.md) ·
[Electronic invoices](docs/guide/e-invoices.md) · [Accessibility and archiving](docs/guide/accessibility.md) ·
[Servers](docs/guide/servers.md) · [All messages](docs/messages.md) · [What stays the same](docs/versions.md)

Four complete programs are in [examples](examples): an invoice, an invoice in a design of its own, a report, and a web
service.

## What is missing

- Folikon only creates PDF files. It does not read, fill in, merge or sign them, and does not convert HTML.
- Arabic, Hebrew, Chinese, Japanese and other scripts that are not Latin, Greek or Cyrillic.
- Password protection, which PDF/A forbids, and forms.
- Some parts of SVG, such as filters, masks and patterns. Each gives a warning; see
  [Images](docs/guide/images.md#svg-and-charts).

## Build and test

You need the .NET 10 SDK, and Docker for the last two commands.

```
dotnet build
dotnet test --project tests/Folikon.Core.Tests          # also Folikon.Layout.Tests, Folikon.Tests, Folikon.EInvoice.Tests
pwsh eng/check-package.ps1                              # the packages and the examples in new projects
dotnet test --project tests/Folikon.Conformance.Tests   # veraPDF, Mustang, approved pictures, examples
pwsh eng/check-platforms.ps1                            # same files everywhere, Native AOT
```

To use local programs instead of Docker, set `FOLIKON_VERAPDF` to the command of veraPDF, and `FOLIKON_JAVA` to Java 17 or
later. The tests download Mustang once, to `artifacts/tools`. Why things are as they are is in the
[design](docs/superpowers/specs/2026-12-27-folikon-v1-design.md).

## Licence

[MIT](LICENSE). Folikon includes fonts and data from others; see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
