# Speed

Creating a document should never be what a user waits for. These are the numbers for an invoice with a logo, an address, a
table, totals, and a footer with page numbers:

| Rows | Pages | Time | Allocated memory | Peak of the program |
|---:|---:|---:|---:|---:|
| 10 | 1 | 5 ms | 1 MB | 55 MB |
| 300 | 11 | 32 to 45 ms | 13 MB | 63 MB |
| 34,000 | 1,134 | 4.0 s | 1.7 GB | 123 MB |

They were measured on 28 December 2026 on a desktop computer from 2018 (Intel Core i7-9700K, one core used) with Windows 11 and
.NET 10.0.14. The first two are the median of many documents, the last one was made once. Two values are the fastest and the
slowest of several measurements. Every file has everything that PDF/A-3a and PDF/UA-1 ask for.

## What to expect

- **The first document of a program takes about a quarter of a second.** .NET compiles the code and loads the fonts. If that
  matters, create a small document when the program starts.
- **Memory grows slowly with the length.** Pages are written as soon as they are finished. Only a little stays for each row
  and page until the end, for example where they are in the file.
- **Several documents at once** use one core each, and share nothing that they would have to wait for.
- **A table of contents at the beginning takes longer.** It needs the numbers of all pages, so the document is laid out twice.
  `Page {0} of {1}` does not have this effect: Folikon leaves room for the number and fills it in at the end.

## Compared with MigraDoc

[MigraDoc](https://docs.pdfsharp.net) 6.2.4 made the same document on the same computer:

| Rows | Folikon | MigraDoc |
|---:|---:|---:|
| 10 | 5 ms | 6 ms |
| 300 | 32 to 45 ms | 92 to 135 ms |
| 34,000 | 4.0 s, peak 123 MB | 60 s, peak 910 MB |

The files are not equal: those of MigraDoc were made without PDF/A and without a structure for screen readers, which is less
work and makes long files smaller (3.6 instead of 9.2 MB for the longest one). Only libraries whose licence allows such a
comparison are listed.

## Measure it yourself

```
pwsh eng/check-speed.ps1
```

The program is in [eng/Speed](../eng/Speed). Every library runs in a process of its own, one after the other. The tests also
have [limits for the memory](../tests/Folikon.Tests/SpeedTests.cs) that a document allocates, so that a change that makes
Folikon slower is noticed at once.
