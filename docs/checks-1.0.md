# Checks for version 1.0

Tests can say whether a file follows the rules. Whether people can use it shows only in the programs that they use. This is what
was looked at before version 1.0, with the four sample files that contain the most: a German invoice, an invoice that uses
everything, a report with 52 pages, and a document in 24 languages.

| Date | Program | What was looked at | Result |
|---|---|---|---|
| 28 December 2026 | PDFium 160 (Chrome, Edge) and pdf.js 6.5 in Firefox 162 | All 80 pages, drawn by both and compared | The same, except for smoothing and rounding to whole pixels |
| 28 December 2026 | Adobe Acrobat Reader 26.3 on Windows 11 | How the files open, first pages, bookmarks, attachments | No error and no question about saving. The bookmarks of the report and the attachments of the invoices are there |
| 28 December 2026 | PAC 2026 (26.1.4) | The four files and the example with a design of its own: PDF/UA, WCAG 2.2 and quality | All fulfilled, after the corrections below |
| 28 December 2026 | The screen reader NVDA 2026.3.3 with Acrobat | A German invoice and the report of the examples, read from beginning to end. What NVDA said was logged and read | Right order, German voice for German text, headings with their level, lists with their length, the description of the chart, and each amount with the header of its column. The amount to pay comes after the sender and the number |
| 28 December 2026 | macOS 15, with the engine of Preview and Safari | The first pages of all samples, and 896 SVG files, compared with PDFium | The same, after the corrections below, except for the rare case under "What stays" |
| Each run of the tests | veraPDF 1.30.4 | All samples, awkward and random documents, the guide and the examples: PDF/A-3a and PDF/UA-1 | All pass |
| Each run of the tests | Mustang 2.27.0 with the rules of Factur-X 1.10 | All kinds of invoices, also with the French rules | All pass |

## What was found and corrected

- The seller's telephone number, e-mail address, tax number and entry in the commercial register were only in the footer of the
  ready-made design. Screen readers skip it, so nobody who needs one would have heard them. They are now also below the totals.
- E-mail addresses and websites on the invoice are links.
- A document with a single heading has a bookmark.
- A table without a header row has its rows directly, because PAC warns about a table body without a head.
- In SVG images, colours that fade to transparent did not fade on macOS, and areas that are clipped by several shapes were in the
  wrong place. The engine of Apple forgets where a page has put a picture as soon as the picture uses a mask. Folikon now
  writes the place into the picture itself.
- On macOS, a thick line had strange ends if an SVG file wrote it as a curve whose control points are at its ends. Folikon now
  writes it as a line. This was not looked at on macOS again.

## What stays

- In a table of contents, NVDA says "link" twice for each entry. PDF recommends two elements there, a reference with a link in
  it, and NVDA reads both.
- On macOS, a round gradient in an SVG file whose two circles are the same only fills this circle.

## Not done yet

- **A person who uses a screen reader every day.** A log shows what is said, not whether it is pleasant to use.
- **Clicking links in Acrobat.** That they lead to the right place is tested in the file.
