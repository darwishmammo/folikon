# Folikon version 1: design

Date: 27 December 2026
Status: approved by the owner on 27 December 2026, and built in five stages. The release candidate 1.0.0-rc.1 is ready since 28 December 2026. Changed with the owner's approval for stage 3 on 27 December, see [E-invoices](#e-invoices), and for stage 5 on 28 December, see [How we prove it works](#how-we-prove-it-works).

The project started under the working name DotPdf. See [The name](#the-name).

## What we are building, and why

A .NET library that creates invoices and reports as PDF files. The documents are sent to business customers in Europe, so invoices must also work as legal e-invoices (Factur-X / ZUGFeRD).

The owner wants this to be the best PDF library there is. Seven established tools and several new free ones already cover "many features", so version 1 aims to be the best at one job: **invoices and reports that are correct, archivable, accessible and pleasant to write in C#.**

### Who it is for

- **Developers** who write .NET business software and need to produce these documents.
- **Recipients**: accounting staff who read the PDF, and the software that imports the invoice data.

### Decided by the owner

- Creation comes first. Conversion comes later.
- Version 1 targets invoices and reports sent to business customers.
- The market is Europe, and e-invoices are part of version 1.
- We write our own engine in pure C# (approach A below).

Everything else in this document is a proposal. The ones most worth checking are listed under [Proposals to check](#proposals-to-check).

## Goals

1. **Correct by default.** Every document Folikon creates passes veraPDF for both PDF/A-3a (archiving) and PDF/UA-1 (accessibility). The developer supplies a title, a language and image descriptions; there is no standards mode to switch on.
2. **Real e-invoices.** Every e-invoice passes the Mustang validator for the EN 16931 profile.
3. **One source for the amounts.** The built-in invoice design and the XML are produced from the same invoice object.
4. **Runs anywhere .NET does.** No native files, no other NuGet packages, no installed fonts needed. Works with trimming and Native AOT.
5. **Same input, same file.** With a fixed date, two runs on any operating system give identical bytes.
6. **Pleasant to use.** Typed, discoverable API, and error messages that say what is wrong, where, and how to fix it.

## Not in version 1

- Reading, merging, editing or signing existing PDFs. This includes PDF letterheads: an SVG or image can be used as a page background instead.
- HTML or Office conversion, and turning PDFs into images.
- Form fields, and password protection (PDF/A forbids encryption).
- Arabic, Hebrew, Indic, Thai, Chinese, Japanese and Korean text.
- A chart builder. Charts are supplied as SVG.
- E-invoices that are XML only, such as XRechnung, Peppol, KSeF (Poland) and FatturaPA (Italy), and delivery to any platform or tax authority.

## What would make this a failure

- **Silent mistakes:** boxes instead of letters, clipped content, or XML that disagrees with the page.
- **False claims:** saying a file is PDF/A or PDF/UA when a validator rejects it.
- **Breaking trust:** changing the licence after people depend on it.
- **Breadth over quality:** adding features before the existing ones are finished.

## Approaches considered

| | A. Own engine in pure C# (chosen) | B. Build on Skia | C. Fork PDFsharp 6.2.4 (MIT) |
|---|---|---|---|
| For | Small, portable, full control of the file | Fast start, excellent text | Fast start, already reads PDFs |
| Against | Most work up front, especially fonts | Large native files; tags, PDF/A and attachments need repair afterwards | Older design; PDF/A support documented as limited; AGPL or paid from version 6.5.0 on |

A was chosen because e-invoices, archiving and accessibility all depend on exact control of what is written to the file.

## How it fits together

```
 Folikon.EInvoice            (later) Folikon.Html
   invoice model, XML,        HTML/CSS to layout tree
   invoice design                   |
        |                           |
        v                           |
 Folikon: fluent C# API              |
        |                           |
        v                           v
 Layout: layout tree, page breaking, tables
        |
        v
 Core: PDF objects, file writer, fonts, images, tags, metadata
```

- Core, Layout and the fluent API are separate assemblies that ship in **one NuGet package, `Folikon`**. Each may only use the layers below it.
- Layout knows nothing about the fluent API. This is what lets HTML plug in later.
- `Folikon.EInvoice` is a **separate package**, because the e-invoice format changes about twice a year.
- Target: .NET 10 and later. Support for .NET 8 and 9 ended on 10 November 2026.
- No global settings. Creating documents on many threads at once is safe.

## The parts

### Core

- Writes PDF 1.7, which PDF/A-3 and PDF/UA-1 are based on, with compressed object streams.
- The PDF object model is designed so that a reader can produce the same objects later.
- Writes to any stream, synchronously or asynchronously, with cancellation. A 1,000-page report must not need all page content in memory at once.
- Includes an sRGB colour profile. Colours are RGB in version 1.

### Fonts and text

- Loads TrueType and OpenType fonts (`.ttf`, `.otf`, `.ttc`) from a file, stream or byte array.
- Embeds only the characters used, with the Unicode mapping needed for copying, searching and PDF/A-3a.
- Supports Latin, Greek and Cyrillic, including kerning, ligatures and combining accents. This covers all official EU languages.
- All text measuring goes through one interface, `ITextShaper`: text, font, language and direction in; positioned glyphs out. A HarfBuzz add-on can replace it later without changing Layout.
- Ships with one default font family (regular, bold, italic, bold italic) under an open licence that permits embedding. It must cover the languages above and have equal-width digits for amount columns.
- Installed system fonts are used only if the developer asks, because they differ between machines.
- Supports a list of fallback fonts. If no font has a character, or the script is unsupported, creation **fails with a clear error** by default. The developer can choose to substitute a visible symbol and receive a warning instead.
- Refuses fonts whose embedding flags forbid embedding.
- Breaks lines by the Unicode rules (UAX #14) and respects soft hyphens. No automatic hyphenation.

### Images

- JPEG, PNG (with transparency), and static SVG: paths, shapes, text, gradients, clipping and transforms.
- SVG stays vector. Unsupported SVG features produce a warning that names the feature.

### Layout

- Building blocks: paragraph with mixed styles, heading, list, column, row, table, image, box (padding, border, background, alignment), line, page break, link.
- Each block is given the available space and answers: it fits, part of it fits and here is the rest, or it does not fit.
- **Tables:** fixed, relative and content-sized columns; column and row spans; repeated header rows; rows stay whole unless taller than a page.
- **Page breaking:** keep-together groups, headings stay with the text that follows, and at least two lines of a paragraph on each side of a break.
- **Pages:** A4 portrait by default; sections can change size, orientation, margins, header and footer; the first page can have its own header.
- **Page numbers and table of contents:** layout first runs without drawing to find page numbers, then draws. If a table of contents changes the page count, the first step repeats until it is stable, up to a fixed limit.
- Content that can never fit causes an error that names the block and its size.
- A debug option draws the outline of every block.

### Accessibility and archiving

- Every block has a meaning: heading level, paragraph, list, table with header cells, figure, table of contents or link. Core writes this as PDF tags. Headers, footers and decoration are marked as such, so screen readers skip them.
- A document needs a title and a language. An image needs a text description or must be marked decorative. If one is missing, creation fails and the message shows the fix.
- One profile for everything: PDF/A-3a plus PDF/UA-1. The PDF Association documents this pairing. The metadata must include the extra schema for the PDF/UA identifier.

### Fluent API

```csharp
Pdf.Create(doc =>
{
    doc.Title("Sales report 2026");
    doc.Culture("de-DE");                       // language, number and date formats

    doc.Footer(f => f.PageNumbers("Seite {0} von {1}"));
    doc.TableOfContents();

    doc.Heading("Umsatz nach Region");
    doc.Image("chart.svg", alt: "Umsatz je Region, Süd führt mit 41 %");
    doc.Table(rows, t =>
    {
        t.Column("Region", x => x.Region);
        t.Column("Umsatz", x => x.Revenue).AsMoney("EUR").AlignRight();
    });
}).Save("report.pdf");
```

- Common documents need no measurements. Sensible spacing and type sizes come from a theme that can be changed.
- Reusable parts are ordinary C# classes or methods.
- Culture is always explicit. Folikon never uses the machine's regional settings.
- Names in this example are indicative. The builder may improve them.

### E-invoices

- **Invoice model:** seller, buyer, VAT numbers, references, delivery date, lines with units, discounts and charges on lines and on the invoice, VAT categories (including zero, exempt, reverse charge, intra-EU supply and export), prepaid amounts, payment terms and IBAN. Covers invoices and credit notes.
- **Amounts** use `decimal`. Folikon calculates line, VAT and invoice totals by the EN 16931 rounding rules.
- **XML:** UN/CEFACT CII in the EN 16931 profile, for Factur-X 1.10 / ZUGFeRD 2.6, which apply from 4 January 2027.
- **Embedding:** attached as `factur-x.xml` with the Factur-X metadata schema. The relationship value is always `Alternative`. The specification (6.2.2) requires it in Germany and allows it in France, where `Data` and `Source` are possible too. It can be overridden, except for German sellers.
- **France:** since 1 September 2026, invoices between French companies need company numbers, electronic addresses, a code for goods or services, and three legal notes. Folikon supports them and names what is missing.
- **Page and XML agree:** the ready-made design shows everything that is in the XML, as the specification demands (BR-HYBRID-17).
- **Checks:** missing or contradictory data is reported before the file is written, in plain language, with the EN 16931 rule number. The full official rule set runs in our tests, not in the package.
- **Three ways to use it:**
  1. `invoice.SavePdf("invoice.pdf")` uses a ready-made design with labels in German, French and English, plus a logo and accent colour.
  2. A custom layout with the invoice object attached. Folikon can't check what a custom layout prints, so the documentation must say so.
  3. A custom layout with XML from another system attached. The PDF side is guaranteed, but the XML is not checked.
- One currency per invoice in version 1.
- The look of the ready-made design is agreed with the owner from mockups before it is built. The owner chose design B "Modern" with line numbers.

## How we prove it works

- **Validators:** on every change, all sample documents go through veraPDF (both standards) and all e-invoices through Mustang. Mustang 2.27.0 supports ZUGFeRD 2.6. These are separate tools used in testing and are never shipped.
- **Pictures:** sample pages are rendered with PDFium and compared with approved images.
- **Platforms:** tests run on Windows, Linux and macOS, plus one Native AOT build that is run, not just compiled.
- **By hand, before each release:** Adobe Acrobat, a browser and macOS Preview; the PAC accessibility checker; and one invoice and one report read with a screen reader. Validators cannot judge whether a description or reading order makes sense.
- **Speed and memory:** measured against MigraDoc 6.2.4, its last version under the MIT licence, with published results. The goals for 1.0 are at most 6 ms for a one-page invoice, 80 ms for one with 300 lines, and 5 s and 150 MB for 34,000 table rows on about 1,100 pages, on the owner's computer. *Changed for stage 5 with the owner's approval on 28 December 2026: the design first asked for a comparison with QuestPDF. Since July 2026, its licence forbids using it primarily to develop or market a competing library.*

Sample documents:

1. One-page German invoice.
2. French invoice with 300 lines and several VAT rates.
3. Reverse-charge credit note in English.
4. Report of about 60 pages with contents, bookmarks, charts and landscape pages.
5. The same text in every official EU language.
6. A 1,000-page table, for speed and memory.

## Build order

Each stage ends with something that works and passes the validators. Each gets its own detailed plan.

1. **Foundation:** file writer, fonts, tags and metadata. Result: a one-page text document that passes both standards.
2. **Layout:** paragraphs, rows, tables, page breaks, headers, footers, and JPEG and PNG images. Result: a complete multi-page invoice.
3. **E-invoices:** model, calculations, XML, embedding and the ready-made design. Result: samples 1 to 3 pass Mustang. **First public preview.**
4. **Reports:** contents, bookmarks, lists, links, SVG and mixed page sizes. Result: samples 4 and 5.
5. **Release 1.0:** speed, documentation, examples, and a stable API.

E-invoices come before reports because the German and French deadlines are already here.

## After version 1

1. **Existing PDFs:** read, merge, stamp, use PDF letterheads, fill forms and sign.
2. **HTML to PDF:** a documented part of HTML/CSS that feeds the same Layout engine, so its output is also tagged and archivable.
3. **HarfBuzz add-on** for Arabic and other complex scripts.

**Where PuppeteerSharp fits.** It controls a real Chrome browser and is MIT-licensed, but needs Chrome (over 100 MB) wherever it runs, so it does not belong in `Folikon`. It can help with the HTML step in two ways:

- **In tests:** print the same HTML with Chrome and compare it with our result.
- **As an optional package:** for pages that need full browser support, including JavaScript. Those PDFs come from Chrome, so our archiving and accessibility guarantees would not apply to them.

Playwright could do the same job. We choose between them when we reach that step.

## Proposals to check

These are proposals, not decisions the owner has made:

1. Folikon is published for other developers under the **MIT licence, permanently**.
2. Documents are **strict by default**: a missing title, language, image description or character stops creation with an error.
3. Folikon creates the invoice XML itself and includes a ready-made invoice design.
4. .NET 10 is the minimum version.
5. Only the EN 16931 profile is supported. The larger EXTENDED profile can follow if users need it.

## The name

The owner chose **Folikon**. The working name, DotPdf, is already used by a .NET PDF library from Atalasoft (Tungsten Automation), which marks it with ® on its website.

On 27 December 2026, Folikon was unused on NuGet, GitHub and npm, and its .com, .net and .dev domains were unregistered. Trademark registers have not been checked. Check EUIPO and TMview **before the first public preview (end of stage 3)**.

## Left to the builder

Internal class design, the exact API names, the default font and colour profile (within the licence limits above), the test framework, the build setup, and how the validators are run.

## Sources

- Factur-X 1.10 / ZUGFeRD 2.6: https://fnfe-mpe.org/factur-x/factur-x_en/
- PDF/A with PDF/UA: https://pdfa.org/download-area/publications/Conforming-to-both-PDFA-&-PDFUA.pdf
- Factur-X and ZUGFeRD in PDF: https://www.pdflib.com/pdf-knowledge-base/zugferd-and-factur-x/
- German deadlines: https://www.truecommerce.com/en-gb/blog/e-invoicing-germany-timeline-deadlines/
- French deadlines: https://entreprendre.service-public.gouv.fr/actualites/A15683
- veraPDF: https://github.com/veraPDF/veraPDF-library
- Mustang: https://github.com/ZUGFeRD/mustangproject
- Atalasoft DotPdf: https://www.atalasoft.com/products/dotpdf
- PuppeteerSharp: https://github.com/hardkoded/puppeteer-sharp
