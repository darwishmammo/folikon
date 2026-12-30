# Getting started

Folikon creates PDF files from C#. This page takes you from an empty project to a finished quote.

## Install

```
dotnet add package Folikon --prerelease
```

You need .NET 10. There is nothing else to install: no native files, no fonts, no browser. For electronic invoices, add
`Folikon.EInvoice` as well; see [Electronic invoices](e-invoices.md).

## The first document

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

<img src="../../tests/Folikon.Conformance.Tests/Approved/guide-getting-started.png" alt="A quote with a heading, a greeting, a table with two items and a total, and a sentence with a date in bold" width="420">

Everything is added from top to bottom. Distances, sizes and colours come from a [theme](text.md#theme), so most
documents need no measurements.

## Two things every document needs

- **`Title`**: what the window of the reader shows, and what a screen reader says first.
- **`Culture`**: the language of the text, and how numbers, money and dates are written. Folikon never uses the settings of
  the computer, because a server in another country would then write other amounts. Use `doc.Format` for values inside
  a text, as for the date above.

If one of them is missing, saving stops with an error that shows the line to add. The same is true for an image without a
description. This way, every document can be read by everybody and archived for decades; see
[Accessibility and archiving](accessibility.md).

## Saving

```csharp
document.Save(stream);                                  // any stream, which stays open
await document.SaveAsync(stream, cancellationToken);    // does not block while it waits for the stream
byte[] bytes = document.ToArray();                      // in memory

foreach (var warning in document.Warnings) Console.WriteLine($"{warning.Code}: {warning.Message}");
```

Only writing is asynchronous. Creating the pages is work for the processor, and `SaveAsync` does it on the thread that calls it.
In a program with windows, use `await Task.Run(() => document.Save(path))`, so that the window does not freeze.

A file is only replaced after everything went well. Warnings are about things you should know, although the document could
be created, such as a part of an SVG image that Folikon cannot draw. All of them are in the [list of messages](../messages.md).

In a web application, use `SaveAsync` with the body of the answer. [Servers](servers.md) shows how, and what to do
about errors.

## Parts that you use again

```csharp
// Reusable parts are ordinary methods. ContainerBuilder is the document itself, a column, a box or a table cell.
public static void Address(ContainerBuilder c, string name, string street, string city)
{
    c.Paragraph(name).Bold().SpaceAfter(0);
    c.Paragraph($"{street}\n{city}");
}
```

Use the builders only inside `Pdf.Create`. Changing one of them afterwards changes the next file that is saved.

## Where to go from here

| Page | What it explains |
|---|---|
| [Text](text.md) | Styles, themes, languages, lists and links |
| [Tables](tables.md) | Columns, totals, spans, and what happens at the end of a page |
| [Pages](pages.md) | Sizes, headers and footers, columns, sections, contents and bookmarks |
| [Images](images.md) | PNG, JPEG and SVG, and charts |
| [Electronic invoices](e-invoices.md) | Factur-X and ZUGFeRD for Germany and France, XRechnung for German authorities |
| [Fonts](fonts.md) | Fonts of your own, and characters that a font lacks |
| [Accessibility and archiving](accessibility.md) | What Folikon guarantees, and what only you can do |
| [Servers](servers.md) | Web applications, threads, memory, and files from strangers |

Complete programs are in the folder [examples](../../examples).
