# Checks for version 1.0

Tests can say whether a file follows the rules. Whether people can use it shows only in the programs that they use. This is what
was looked at before version 1.0, with the four sample files that contain the most: a German invoice, an invoice that uses
everything, a report with 52 pages, and a document in 24 languages.

| Date | Program | What was looked at | Result |
|---|---|---|---|
| 28 December 2026 | PDFium 160 (Chrome, Edge) and pdf.js 6.5 in Firefox 162 | All 80 pages, drawn by both and compared | The same, except for smoothing and rounding to whole pixels |
| 28 December 2026 | Adobe Acrobat Reader 26.3 on Windows 11 | How the files open, first pages, bookmarks, attachments | No error and no question about saving. The bookmarks of the report and the attachments of the invoices are there |
| Each run of the tests | veraPDF 1.30.4 | All samples, awkward and random documents, the guide and the examples: PDF/A-3a and PDF/UA-1 | All pass |
| Each run of the tests | Mustang 2.27.0 with the rules of Factur-X 1.10 | All kinds of invoices, also with the French rules | All pass |

## Not done yet

- **PAC 2026**, which checks accessibility with other rules than veraPDF.
- **A screen reader** such as NVDA. That everything is marked and in the right order is tested. How it sounds is not.
- **Preview on macOS.** The pipeline makes pictures there once the repository is on GitHub. Somebody has to look at them.
- **Clicking links in Acrobat.** That they lead to the right place is tested in the file.
