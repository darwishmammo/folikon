# Folikon

A .NET library for creating invoices and reports as PDF files that are correct, archivable and
accessible by default.

> **Status: early foundation.** There is no public API or NuGet package yet. The core can write
> tagged text documents. Layout, tables and the C# API come next, then e-invoices
> (Factur-X / ZUGFeRD).

## What works today

- Every document conforms to **PDF/A-3a** (archiving) and **PDF/UA-1** (accessibility), checked with
  [veraPDF](https://verapdf.org). What would break them, such as a skipped heading level, is refused with
  an error that says how to fix it.
- Text in all 24 official EU languages: Latin, Greek and Cyrillic, with kerning, ligatures and
  accents that match [HarfBuzz](https://harfbuzz.github.io).
- TrueType and OpenType fonts, embedded with only the characters that are used. Noto Sans is built in.
- Damaged fonts, and fonts built to overload a server, give an error within a moment.
- Pure C# without native files or other packages. Works with trimming and Native AOT.
- The same input gives the same file, byte for byte, on Windows, Debian and Alpine Linux, on Intel and ARM processors
  (with the .NET builds from Microsoft).

## Known gaps

- Fonts that keep their kerning only in the old `kern` table, as some older fonts do, are shown without kerning.
- All text is marked with the language of the document. Text in another language cannot be marked yet.
- Pages smaller than 3 points, and titles longer than about 32,000 bytes, are accepted but break PDF/A.
- Variable fonts use their default style, without the letter forms that depend on the style.

## Build and test

You need the .NET 10 SDK, and Docker for the last two commands.

```
dotnet build
dotnet test --project tests/Folikon.Core.Tests
dotnet test --project tests/Folikon.Conformance.Tests   # veraPDF and rendering
pwsh eng/check-platforms.ps1                            # same files everywhere, Native AOT
```

To use a local veraPDF instead of Docker, set `FOLIKON_VERAPDF` to its command.

## Documents

- [Design of version 1](docs/superpowers/specs/2026-12-27-folikon-v1-design.md)
- [Plan for stage 1](docs/superpowers/plans/2026-12-27-stage-1-foundation.md)

## Licence

[MIT](LICENSE). Folikon includes fonts and data from others; see
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
