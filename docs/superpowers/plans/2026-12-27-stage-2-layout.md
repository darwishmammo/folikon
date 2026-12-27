# Folikon Stage 2 (Layout) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A developer can write a complete multi-page invoice in C# with paragraphs, rows, tables, images, headers and footers, and the PDF passes PDF/A-3a and PDF/UA-1.

**Architecture:** Two new assemblies on top of `Folikon.Core`. `Folikon.Layout` holds a tree of immutable blocks; each block is given a space and returns a drawable part and, if needed, the rest as another block. `Folikon` is the public C# API that builds this tree. All three ship in one NuGet package. Core gains images, table tags, culture formats, line breaking and old-style kerning.

**Tech Stack:** C# 14 on .NET 10, xUnit v3, HarfBuzz, PdfPig, PDFium with SkiaSharp (tests only), veraPDF in Docker.

**Spec:** `docs/superpowers/specs/2026-12-27-folikon-v1-design.md`

## What the result looks like

Task 13 builds this API. It is the part most worth the owner's attention.

```csharp
Pdf.Create(doc =>
{
    doc.Title("Rechnung 2026-117");
    doc.Culture("de-DE");                                   // language, number and date formats
    doc.Theme(new Theme { Accent = Color.FromHex("#1F4E79") });
    doc.Footer(f => f.PageNumbers("Seite {0} von {1}"));

    doc.Row(row =>
    {
        row.Item(i => i.Paragraph("Kunde GmbH\nHauptstraße 1\n10115 Berlin"));
        row.Item(50.Mm, i => i.Image("logo.png", alt: "Logo der Muster GmbH"));
    });
    doc.Heading("Rechnung 2026-117");
    doc.Paragraph(p => p.Text("Zahlbar bis ").Text(doc.Format.LongDate(due)).Bold());

    doc.Table(lines, t =>
    {
        t.Column("Leistung", x => x.Text);
        t.Column("Menge", x => x.Quantity).AsNumber(decimals: 2);
        t.Column("Betrag", x => x.Total).AsMoney("EUR");
        t.Total("Gesamtbetrag", total);
    });
}).Save("rechnung.pdf");
```

## Global Constraints

- Everything in the stage 1 plan's Global Constraints still applies, in particular: `net10.0`, no NuGet packages in `src`, warnings as errors, AOT compatible, no machine culture, no `string.Normalize` or `CultureInfo.GetCultureInfo`, no static mutable state, identical bytes on every system.
- The clock is read in one place only: `Pdf.Create`, when the developer sets no date.
- Layering: `Folikon` → `Folikon.Layout` → `Folikon.Core`. A layer never refers to one above it. Only `Folikon` and the exception types are `public`.
- Distances inside the engine are `double` points (1/72 inch), measured from the top left.
- Content is never clipped, overlapped or dropped. What can never fit gives a `DocumentException` that names the block, its size and the space it had.
- Every error message says what is wrong, where, and how to fix it.
- `src` files are UTF-8; third-party data is listed in `THIRD-PARTY-NOTICES.md`.

**Verified with veraPDF 1.30.4 on 27 December 2026.** Rejected: an empty cell missing from the structure (7.2-43), a column span that is not stated (7.2-43), a header cell without `Scope` (7.5-1), a figure without `Alt` (7.3-1), a CMYK image (6.2.4.3-3). **Accepted although not accessible, so our own tests must catch them:** a table without any header cell, and a figure without `BBox`.

## Review Focus

1. **A photo from a phone** is stored sideways with a rotation note (EXIF orientation). It must appear upright. Test in Task 5.
2. **Missing data:** `null` or empty text in a cell, address line or paragraph must neither crash nor shift a table's columns. Tests in Tasks 11 and 13.
3. **A long unbroken text**, such as an IBAN or web address in a narrow column, must wrap inside its column. An amount must never be broken in two; if it cannot fit, creation fails. Tests in Tasks 8 and 11.
4. **Content at the page edge:** a table row taller than a page, or rows that end exactly at the bottom, must lose nothing, repeat nothing and never loop. Test in Task 12.
5. **Saving over an existing file** when creation fails halfway must leave the old file as it was. Test in Task 13.

## File Structure

```
src/Folikon.Core/
  Fonts/KerningTable.cs             old 'kern' table
  Images/                           RasterImage, PngDecoder, JpegReader, EmbeddedImage
  Text/LineBreaker.cs               Unicode line breaking (UAX #14)
  Formatting/                       CultureFormat, CultureData.g.cs
  Documents/                        StructureElement (tables, figures, language), PageCanvas (images)
src/Folikon.Layout/
  Block.cs  LayoutContext.cs        the contract between blocks and pages
  Text/                             TextStyle, ParagraphBlock, LineBuilder
  Blocks/                           StackBlock, BoxBlock, SpacerBlock, ImageBlock, PageBreakBlock, KeepTogetherBlock
  Columns/                          ColumnWidths, RowBlock, TableBlock
  Pages/                            PageTemplate, DocumentLayout
src/Folikon/                        public API and package: Pdf, PdfDocument, builders, Theme, Length, Color
eng/CultureTables/                  generates CultureData.g.cs from CLDR 48.0.0
eng/check-package.ps1               packs, then uses the package from a new project
tests/Folikon.Layout.Tests/  tests/Folikon.Tests/
tests/Shared/InvoiceSample.cs       the stage's result, written with the public API only
tests/Folikon.Conformance.Tests/Approved/*.png
```

Work on branch `stage-2-layout`, created from `main`. Commit this plan first.

---

### Task 1: Close the small gaps of stage 1

**Files:**
- Modify: `Fonts/FontFace.cs`, `Fonts/CffFile.cs`, `Fonts/Layout/GlyphDefinitions.cs`, `Documents/{DocumentWriter,DocumentProperties,PageCanvas,EmbeddedFont,StructureElement}.cs` (all in `src/Folikon.Core`), `.github/workflows/ci.yml`, `README.md`
- Test: `tests/Folikon.Core.Tests/Documents/DocumentWriterTests.cs`, `Fonts/FontFaceTests.cs`

**Interfaces:**
- Produces: `FontFace.CheckOutline(ushort glyph)`, called by `EmbeddedFont` the first time a glyph is used. `StructureElement.Owner` identifies the document an element belongs to.

- [ ] **Step 1: Write the failing tests**
  - `A_damaged_glyph_is_reported_when_it_is_drawn`: Noto Sans whose `loca` entry after `b` is `0xFFFFFFFF`; drawing `"abc"` throws `FontException` from `DrawText`, and the message contains `'Noto Sans'`.
  - `A_font_with_a_broken_glyph_definition_table_still_works`: `GDEF` replaced by 3 bytes; shaping `"Affe"` equals the result with an empty `GDEF`.
  - `Refuses_pages_smaller_than_the_standard_allows`: `BeginPage(2.9, 100)` throws `ArgumentOutOfRangeException`; `BeginPage(3, 3)` works.
  - `Refuses_texts_that_are_too_long_for_the_file`: a title of 40,000 `a`, and 20,000 `ä`, each throw `DocumentException` containing `32,767 bytes`; the same for joined keywords.
  - `Refuses_an_element_of_another_document`: `ArgumentException` from `DrawText`.
  - `A_refused_drawing_leaves_no_trace`: after a caught `DrawText(…, x: double.NaN, …)` (`ArgumentOutOfRangeException`), the finished bytes equal those of a document without that call. Same for infinity and a size of 0.
  - `Cancelling_gives_a_cancelled_task`: `FinishAsync(cancelled)` returns normally and the task `IsCanceled`.
- [ ] **Step 2: Run and see them fail.** `dotnet test --project tests/Folikon.Core.Tests --filter-class "*DocumentWriterTests" "*FontFaceTests"`
- [ ] **Step 3: Implement.** Wrap font errors that occur after loading so that they name the family. Remove `CffFile.GetCid`; its tests use `FindNamedGlyph`.
- [ ] **Step 4: Add a Native AOT row to the `sample-hashes` CI job** (`ubuntu-latest`, `dotnet publish tests/Folikon.Smoke -c Release -p:PublishAot=true`, run the binary), so that `same-files` compares four results. Remove the closed gaps from the README's list.
- [ ] **Step 5: Run the whole suite and see it pass.** Core tests in both culture modes, and conformance.
- [ ] **Step 6: Commit** `fix: name damaged fonts early and refuse input that breaks the standards`

---

### Task 2: Kerning from the old `kern` table

About a third of the fonts on a normal Windows computer, such as Arial Narrow, store kerning only there.

**Files:**
- Create: `src/Folikon.Core/Fonts/KerningTable.cs`
- Modify: `src/Folikon.Core/Fonts/Layout/FontLayout.cs`, `Fonts/Layout/LayoutTable.cs`
- Test: `tests/Folikon.Core.Tests/Text/PositioningTests.cs`, `Fonts/TestFonts.cs`

**Interfaces:**
- Produces: `static KerningTable? KerningTable.Load(FontFace font)`, `int Get(ushort left, ushort right)`, and `void Apply(GlyphBuffer buffer)`. `LayoutTable.HasFeature(string script, string? language, string feature) : bool`.
- `TestFonts.WithTables(byte[] font, params (string Tag, byte[]? Content)[] tables)`: rebuilds the font file with a sorted table directory; `null` removes a table.

- [ ] **Step 1: Write the failing tests.** Build Noto Sans without `GPOS` and with a version 0 `kern` table: format 0 pairs A–V −80, V–A −80, T–o −120, plus a second subtable with A–V −7.
  - `Old_kerning_matches_HarfBuzz`: `"AVATAR To We"`, `"A\u0301V"` and `"A\u00ADV"` give the same glyphs, advances and offsets as HarfBuzz.
  - `New_kerning_wins_if_a_font_has_both`: with `GPOS` kept, the result equals the unchanged font.
  - Add a hostile case to `HostileFontTests`: 65,535 subtables that share one list of pairs finish or throw `FontException` within the time limit.
- [ ] **Step 2: Run and see them fail.** `--filter-class "*PositioningTests"`
- [ ] **Step 3: Implement.** Version 0, horizontal, format 0 only; other subtables are skipped. Use the table only if `GPOS` has no `kern` feature for the script. Accents are skipped when looking for pairs. HarfBuzz gives half of the value to each glyph of the pair; follow it. All work goes through `GlyphBuffer.Spend`.
- [ ] **Step 4: Run and see them pass.** Then compare all installed fonts with HarfBuzz for `"AVATAR To We"` in a throwaway program. Expected: far fewer differences than the 106 of 339 found in the stage 1 review; look into any font that still differs and note the cause.
- [ ] **Step 5: Commit** `feat: read kerning from the old kern table`

---

### Task 3: Tags for tables, figures and other languages

**Files:**
- Modify: `src/Folikon.Core/Documents/{StructureElement,DocumentWriter,PageCanvas,EmbeddedFont}.cs`
- Test: `tests/Folikon.Core.Tests/Documents/StructureTests.cs`, `tests/Folikon.Conformance.Tests/AwkwardDocuments.cs`

**Interfaces:**
- Produces:
  ```csharp
  internal enum StructureType { Document, Heading1, …, Heading6, Paragraph, Span, Group, Table, TableHead, TableBody, TableFoot, TableRow, HeaderCell, Cell, Figure }
  // PDF names: Span, Div, Table, THead, TBody, TFoot, TR, TH, TD, Figure
  internal enum HeaderScope { Column, Row }
  // new on StructureElement, all settable until the document is finished:
  string? Language;  string? Description;  int ColumnSpan = 1;  int RowSpan = 1;  HeaderScope Scope = Column;
  internal enum DecorationKind { Layout, Header, Footer }
  // new on PageCanvas:
  DecorationKind Decoration { get; set; }     // applies to everything drawn as decoration from now on
  ```

- [ ] **Step 1: Write the failing tests**
  - `Table_cells_state_their_scope_and_spans`: `TH` has `/A <</O /Table /Scope /Column>>`; a cell with `ColumnSpan = 2` has `/ColSpan 2`; spans of 1 are not written.
  - `Empty_cells_stay_but_other_empty_elements_do_not`: a row with cells `"a"`, empty, `"c"` has three `TD`; an empty paragraph next to the table is left out; a table without any content is left out completely.
  - `Another_language_is_stated_on_its_element`: `/Lang (fr-FR)` on a `Span` inside a `P`.
  - `Headers_and_footers_are_marked_as_such`: with `Decoration = Footer`, the content has `/Artifact <</Type /Pagination /Subtype /Footer>> BDC`; the default stays `/Artifact BMC`.
  - `A_figure_without_a_description_is_refused`: `DocumentException` from `Finish`.
  - `A_hyphen_at_a_line_break_is_stored_as_a_soft_hyphen`: a run with text `"\u00AD"` and a hyphen glyph is stored as U+00AD, not U+FFFD.
  - Awkward documents: `table` (sections, both spans, an empty cell, row headers) and `languages` pass both standards.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run core and conformance tests and see them pass.**
- [ ] **Step 5: Commit** `feat: tag tables, figures and text in other languages`

---

### Task 4: Read PNG images

**Files:**
- Create: `src/Folikon.Core/Images/{RasterImage,PngDecoder,ColorProfile}.cs`, `tests/assets/PngSuite/` (176 images and `PngSuite.LICENSE` from `http://www.schaik.com/pngsuite/PngSuite-2017jul19.zip`)
- Modify: `src/Folikon.Core/FolikonException.cs`, `THIRD-PARTY-NOTICES.md`
- Test: `tests/Folikon.Conformance.Tests/PngTests.cs` (SkiaSharp is available there), `tests/Folikon.Core.Tests/Images/ImageErrorTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public sealed class ImageException : FolikonException
  internal sealed class RasterImage
  {
      static RasterImage Load(ReadOnlyMemory<byte> file, Action<Diagnostic>? report = null);   // PNG or JPEG, by content
      int Width { get; }  int Height { get; }        // as shown, after any rotation
      PixelData? Pixels { get; }                     // PNG
      JpegData? Jpeg { get; }                        // JPEG, Task 5
      byte[]? ColorProfile { get; }                  // a checked ICC profile, or null for sRGB
      string ContentHash { get; }                    // SHA-256, so that equal images are stored once
  }
  internal sealed record PixelData(int Channels, byte[] Colors, byte[]? Alpha);   // 8 bits; 1 or 3 channels
  ```

- [ ] **Step 1: Write the failing tests**
  - `Decodes_every_image_of_the_png_suite_like_Skia`: for each file not starting with `x`, colour and alpha differ from Skia's unpremultiplied RGBA, decoded without colour management, by at most 1 (compare only pixels that are not fully transparent).
  - `Refuses_every_damaged_image_of_the_png_suite`: each `x*.png` throws `ImageException`.
  - `Damaged_images_load_or_throw_quickly`: `basi6a08.png` cut at every length, and 500 copies with 5 random bytes changed (seed 1): only `ImageException`, within 10 seconds in total.
  - `Refuses_an_image_that_would_unpack_to_gigabytes`: a valid header of 60,000 × 60,000 with little data throws `ImageException` containing `50 million pixels`, and allocates less than 10 MB.
  - `Names_the_format_it_was_given`: data starting like GIF, WebP, BMP, TIFF, HEIC, SVG and PDF each gives an `ImageException` with that name and `Convert it to PNG or JPEG`.
  - `Keeps_a_valid_colour_profile_and_reports_a_broken_one`: a PNG with an `iCCP` chunk returns the profile; with a damaged profile it returns `null` and reports `FOL002`.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement.** All colour types, bit depths 1 to 16 (16 keeps the high byte), `tRNS`, Adam7. Check chunk checksums. Alpha that is 255 everywhere becomes `null`. A colour profile counts as valid if its stated size matches, it has the `acsp` signature, major version 2 or 4, class `mntr`, `scnr`, `prtr` or `spac`, and a colour space that matches the channels.
- [ ] **Step 4: Run and see them pass.**
- [ ] **Step 5: Commit** `feat: read PNG images`

---

### Task 5: Read JPEG images and draw images

**Files:**
- Create: `src/Folikon.Core/Images/{JpegReader,EmbeddedImage}.cs`
- Modify: `src/Folikon.Core/Documents/{PageCanvas,DocumentWriter}.cs`
- Test: `tests/Folikon.Conformance.Tests/ImageRenderingTests.cs`, `tests/Folikon.Core.Tests/Images/{JpegTests,EmbeddedImageTests}.cs`

**Interfaces:**
- Consumes: `RasterImage`, `StructureType.Figure`, `DecorationKind`.
- Produces: `PageCanvas.DrawImage(StructureElement? figure, RasterImage image, double x, double y, double width, double height)`. A `null` figure means decoration. `internal sealed record JpegData(ReadOnlyMemory<byte> File, int StoredWidth, int StoredHeight, int Channels, int Orientation)`.

- [ ] **Step 1: Write the failing tests.** Make the JPEG with SkiaSharp: 40 × 20 pixels, left half red, right half blue.
  - **Review Focus 1:** `Photos_appear_upright_whatever_their_rotation_note`: for each EXIF orientation 1 to 8, in both byte orders, insert the note into the file, draw the image into a box of its shown proportions, render with PDFium, and compare the colours at the four corners with a table worked out from the EXIF definition. Orientation 6 and 8 swap `Width` and `Height`.
  - `Stores_the_original_file_without_loss`: the PDF contains the JPEG's bytes unchanged with `/DCTDecode`.
  - `Explains_what_to_do_with_an_unsuitable_jpeg`: 4 channels gives `ImageException` containing `CMYK` and `Save it as RGB`; 12-bit and arithmetic-coded files name the reason; a file without its end marker is `incomplete`.
  - `Transparent_images_show_what_is_behind_them`: a half-transparent PNG over a green area renders as the mix (± 3).
  - `The_same_image_is_stored_once`: drawn on 3 pages, and loaded twice from equal bytes: one image object in the file.
  - `A_figure_states_where_it_is`: `/A <</O /Layout /Placement /Block /BBox [x0 y0 x1 y1]>>` in PDF coordinates (veraPDF does not check this).
  - `Damaged_files_load_or_throw_quickly`, as in Task 4.
  - Awkward documents: `images` (grey, RGB, transparent, rotated, with colour profile, decorative) passes both standards.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement.** Colours are `DeviceRGB` or `DeviceGray`, or `ICCBased` if there is a profile; equal profiles are stored once. Transparency becomes an `SMask`. Never set `/Interpolate true`. PNG rows are stored with PNG predictor 15 and the filter that gives the smallest sum of absolute values per row.
- [ ] **Step 4: Run and see them pass.**
- [ ] **Step 5: Commit** `feat: read JPEG images and draw images`

---

### Task 6: Where lines may break

**Files:**
- Create: `src/Folikon.Core/Text/LineBreaker.cs`, `tests/assets/LineBreakTest-17.0.0.txt.gz`
- Modify: `eng/UnicodeTables/Program.cs` (adds `LineBreak.txt`, `EastAsianWidth.txt`, `emoji/emoji-data.txt`), `src/Folikon.Core/Text/UnicodeData.g.cs`
- Test: `tests/Folikon.Core.Tests/Text/LineBreakerTests.cs`

**Interfaces:**
- Produces: `enum LineBreak : byte { No, Allowed, Required }` and `static LineBreak[] LineBreaker.Find(string text)`. Entry `i` says whether the line may or must end after UTF-16 unit `i`. The last entry is `Required`.

- [ ] **Step 1: Write the failing tests**
  - `Matches_every_line_of_the_Unicode_test_file`: all 19,338 lines. A mismatch prints the line with its comment.
  - `Amounts_dates_and_references_stay_whole`: no break inside `1.234,50\u00A0€`, `1\u202F234,50\u00A0€`, `\u22121\u00A0234,50\u00A0kr`, `€\u00A0-1.234,50`, `CHF-1'234.50`, `31.12.2026`, `19\u00A0%`.
  - `Breaks_after_soft_hyphens_and_spaces`: `"Donau\u00ADdampf schiff"` allows breaks after index 5 and 11 only.
  - `\r\n` gives one required break, after the `\n`.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement** UAX #14 for Unicode 17.0.0, including LB15a, LB15b, LB19a, LB20a, LB21a, LB28a and LB30b. No tailoring.
- [ ] **Step 4: Run and see them pass**, also in invariant culture mode.
- [ ] **Step 5: Commit** `feat: find line breaks by the Unicode rules`

---

### Task 7: Numbers, money and dates for each country

.NET on Alpine has no culture data, so Folikon brings its own.

**Files:**
- Create: `eng/CultureTables/` (console tool), `src/Folikon.Core/Formatting/{CultureFormat.cs,CultureData.g.cs}`
- Modify: `Folikon.slnx`, `THIRD-PARTY-NOTICES.md` (CLDR, Unicode licence)
- Test: `tests/Folikon.Core.Tests/Formatting/CultureFormatTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  internal sealed class CultureFormat
  {
      static CultureFormat Get(string name);          // "de-DE"; case does not matter; "de" gives the main country
      static IReadOnlyList<string> Supported { get; }
      string Name { get; }  string Language { get; }
      string Number(decimal value, int decimals);
      string Money(decimal value, string currency);   // ISO 4217 code; decimals from CLDR, 2 for most
      string Percent(decimal fraction, int decimals = 0);     // 0.19 is 19 %
      string Date(DateOnly date);                      // numeric, always with a four-digit year
      string LongDate(DateOnly date);
  }
  ```

- [ ] **Step 1: Write the failing tests** with these exact values:

  | Culture | Call | Result |
  |---|---|---|
  | de-DE | `Money(-1234.5m, "EUR")` | `-1.234,50\u00A0€` |
  | de-AT | `Money(-1234.5m, "EUR")` | `-€\u00A01.234,50` |
  | de-CH | `Money(-1234.5m, "CHF")` | `CHF-1'234.50` |
  | fr-FR | `Money(1234.5m, "EUR")` | `1\u202F234,50\u00A0€` |
  | sv-SE | `Money(-1234.5m, "SEK")` | `\u22121\u00A0234,50\u00A0kr` |
  | nl-NL | `Money(-1234.5m, "EUR")` | `€\u00A0-1.234,50` |
  | en-IE | `Money(1234.5m, "EUR")` | `€1,234.50` |
  | en-GB | `Money(1234.5m, "SEK")` | `SEK\u00A01,234.50` |
  | da-DK | `Money(1234.5m, "DKK")` | `1.234,50\u00A0kr.` |
  | es-ES | `Money(1234.5m, "EUR")` | `1.234,50\u00A0€` |
  | de-DE | `Percent(0.19m)`, `Percent(0.055m, 1)` | `19\u00A0%`, `5,5\u00A0%` |
  | de-DE | `Number(-0.004m, 2)`, `Number(2.345m, 2)`, `Number(-2.345m, 2)` | `0,00`, `2,35`, `-2,35` |
  | de-DE | `Date`, `LongDate` of 5 January 2027 | `05.01.2027`, `5. Januar 2027` |
  | fr-FR | same | `05/01/2027`, `5 janvier 2027` |
  | sv-SE | `Date` | `2027-01-05` |
  | pl-PL | `LongDate` | `5 stycznia 2027` |
  | hu-HU | same two | `2027. 01. 05.`, `2027. január 5.` |
  | lv-LV | `LongDate` | `2027. gada 5. janvāris` |
  | es-ES | same two | `5/1/2027`, `5 de enero de 2027` |

  Also: `Get("xx-YY")` throws `DocumentException` that lists the supported names. `Money(1, "EURO")` throws `DocumentException`. Every supported culture formats every value without an exception, and all resulting characters exist in Noto Sans.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement the generator** from CLDR 48.0.0 JSON (`https://raw.githubusercontent.com/unicode-org/cldr-json/48.0.0/cldr-json/`: `cldr-numbers-full`, `cldr-dates-full`, `cldr-core/supplemental/currencyData.json`) for: bg-BG cs-CZ da-DK de-AT de-CH de-DE de-LU el-CY el-GR en-GB en-IE en-MT en-US es-ES et-EE fi-FI fr-BE fr-CH fr-FR fr-LU ga-IE hr-HR hu-HU is-IS it-CH it-IT lt-LT lv-LV mt-MT nb-NO nl-BE nl-NL pl-PL pt-PT ro-RO sk-SK sl-SI sv-FI sv-SE.
- [ ] **Step 4: Implement `CultureFormat`.** Round half away from zero. Always group thousands, as .NET does, so that columns line up. The `date` is CLDR's short pattern with `yy` or `y` as four digits. A currency without a local symbol shows its code. Letters and digits next to each other get U+00A0 between them. A value that rounds to zero has no minus sign.
- [ ] **Step 5: Run and see them pass**, also in invariant culture mode.
- [ ] **Step 6: Commit** `feat: format numbers, money and dates without system culture data`

---

### Task 8: Layout project and paragraphs

**Files:**
- Create: `src/Folikon.Layout/` with `Block.cs`, `LayoutContext.cs`, `Text/{TextStyle,LineBuilder,ParagraphBlock}.cs`; `tests/Folikon.Layout.Tests/`
- Modify: `Folikon.slnx`, `src/Folikon.Core/Folikon.Core.csproj` (`InternalsVisibleTo`)
- Test: `tests/Folikon.Layout.Tests/Text/ParagraphTests.cs`

**Interfaces:**
- Consumes: `TextPreparer`, `LineBreaker`, `PageCanvas`, `StructureElement`.
- Produces, the contract for all later tasks:
  ```csharp
  /// Free space for a block. IsFresh: nothing is above it, so the next page would not offer more.
  internal readonly record struct Space(double Width, double Height, bool IsFresh);

  /// Part: what fits, or null. Rest: what is left, or null when complete. Never both null.
  internal readonly record struct Placement(Fragment? Part, Block? Rest);

  internal abstract class Fragment { double Height { get; } abstract void Draw(PageCanvas page, double x, double y); }

  /// Least: narrower cannot be shown. Comfortable: no word is broken. Full: nothing wraps.
  internal readonly record struct WidthNeeds(double Least, double Comfortable, double Full);

  internal abstract class Block
  {
      double SpaceBefore { get; init; }  double SpaceAfter { get; init; }   // only between blocks
      virtual bool StaysWithNext => false;
      abstract string Description { get; }                                  // for errors: "the image 'logo.png'"
      abstract Placement Place(Space space, LayoutContext context);
      abstract WidthNeeds MeasureWidth(LayoutContext context);
      virtual void AddStructure(StructureElement parent);                   // never called for decoration
  }
  internal sealed class LayoutContext(IReadOnlyList<FontFamily> fallbacks, MissingCharacterPolicy policy, Action<Diagnostic> report)
  { int PageNumber; int PageCount; IReadOnlyList<ShapedRun> Shape(string text, TextStyle style); }

  internal sealed record FontFamily(FontFace Regular, FontFace? Bold = null, FontFace? Italic = null, FontFace? BoldItalic = null);
  internal sealed record TextStyle(FontFamily Font, double Size, RgbColor Color, string Language, bool Bold = false, bool Italic = false, double LineHeight = 1.4);
  internal abstract record Inline(TextStyle Style);     // TextInline(string Text), PageNumberInline, PageCountInline
  internal enum TextAlignment { Left, Center, Right }
  internal sealed class ParagraphBlock(IReadOnlyList<Inline> content, TextAlignment alignment, int headingLevel = 0, bool breaksWords = true) : Block
  ```
- Rules: `Part == null` is only allowed if `!space.IsFresh`. On a fresh page a block places something or throws `DocumentException`. `AddStructure` runs once for the whole tree, in reading order, before the first page is drawn. A block without structure draws itself as decoration.

- [ ] **Step 1: Create the projects** with the same settings as `Folikon.Core`. Tests read the result with PdfPig through a helper `LayoutTest.Draw(Block, double width, double height) : PdfInspector` that uses one page after another.
- [ ] **Step 2: Write the failing tests**
  - `Fills_lines_without_exceeding_the_width`: for the German sample text and widths 60, 61, …, 300, no line's visible part is wider than the width, and the first word of each line would not have fitted on the line before.
  - `Keeps_every_character`: the extracted text equals the input, for all EU sentences at widths 40, 90 and 200. Each line that ends at a space or `\n` has a space at its end in the file, so screen readers do not join words.
  - `Newlines_start_a_new_line_and_tabs_count_as_a_space`: `"a\r\nb\n\nc\td"` gives lines `a`, `b`, an empty line, `c d`.
  - `Shows_a_hyphen_where_a_soft_hyphen_breaks_the_line`: visible hyphen, stored as U+00AD; no hyphen if the word fits. An `f\u00ADf` that is broken loses its ligature and still fits.
  - **Review Focus 3:** `A_word_wider_than_the_line_is_broken_between_letters`: `"DE89370400440532013000"` at width 50 stays within 50 points and keeps all characters; a letter and its accent stay together. With `breaksWords: false` it throws `DocumentException` containing the text, its width and the available width.
  - `Aligns_lines`: right-aligned lines end within 0.01 points of the right edge, ignoring trailing spaces.
  - `Lines_have_the_same_height_whatever_the_fallback_font`: height is `Size × LineHeight` of the largest style in the line; the baseline is where CSS puts it (extra space halved above and below).
  - `Leaves_at_least_two_lines_on_each_page`: a paragraph of 5 lines in space for 4 places 3; of 3 lines in space for 2 places nothing; on a fresh page it always places at least one line.
  - `Uses_the_built_in_font_as_last_resort`: a company font without U+2212 still shows `−5`, in the same weight.
  - `A_missing_font_style_is_an_error`: bold text with a family that has no bold throws `DocumentException` naming the family.
  - `Text_in_another_language_gets_its_own_element`.
  - An empty paragraph has height 0, places a part, and leaves no element.
- [ ] **Step 3: Run and see them fail.** `dotnet test --project tests/Folikon.Layout.Tests`
- [ ] **Step 4: Implement.** Shape the whole paragraph once and cut lines out of the glyphs. Shape a line again only if it does not end after a space, and go back one break if it no longer fits. Keep the lines of a paragraph for the last width, so the counting run and the drawing run do not both build them. The rest of a paragraph starts at a text position, not a line number. `LayoutContext` keeps up to 4,096 shaped texts and forgets them all when full.
- [ ] **Step 5: Run and see them pass**, also in invariant culture mode.
- [ ] **Step 6: Commit** `feat: lay out paragraphs`

---

### Task 9: Blocks that contain or follow others

**Files:**
- Create: `src/Folikon.Layout/Blocks/*.cs`
- Test: `tests/Folikon.Layout.Tests/Blocks/{StackTests,BoxTests,ImageBlockTests}.cs`, `FakeBlock.cs`

**Interfaces:**
- Produces: `StackBlock(IReadOnlyList<Block> children)`, `BoxBlock(Block content, BoxStyle style)`, `SpacerBlock(double height)`, `LineBlock(double thickness, RgbColor color)`, `PageBreakBlock`, `KeepTogetherBlock(Block content)`, `ImageBlock(RasterImage image, string? alt, string name, double? width, double? height, HorizontalAlignment alignment)`.
  `BoxStyle(Edges Padding, RgbColor? Background, double BorderWidth, RgbColor BorderColor, HorizontalAlignment Alignment, double? Width)`; `Edges(double Top, double Right, double Bottom, double Left)`.
- Test helper: `FakeBlock(double height, double? step = null, bool staysWithNext = false)`; `step` is the smallest part it can be split into.

- [ ] **Step 1: Write the failing tests**
  - `Space_between_blocks_is_the_larger_of_both_and_disappears_at_the_top_of_a_page`.
  - `A_heading_moves_to_the_next_page_with_its_text`: heading 20, then a block of 50 with step 30, in space 45: nothing is placed after the block before the heading. A chain of two headings moves as one. If the chain is alone on a fresh page, it is placed anyway.
  - `Kept_together_blocks_move_as_one_unless_taller_than_a_page`.
  - `A_page_break_ends_the_page` but never produces an empty page at the start, at the end, or twice in a row.
  - `A_box_that_continues_has_a_complete_border_on_each_page`; padding applies to each part.
  - `Images_fit_the_width_and_never_grow`: 1 pixel is 0.75 points unless a size is given; larger images shrink to the available width and, on a fresh page, to its height; proportions stay. A given size that does not fit a fresh page throws `DocumentException` with the name and both sizes.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement.** `StackBlock` places children in turn. If the child after a `StaysWithNext` chain places nothing, it goes back to the start of the chain, unless the chain starts on a fresh page.
- [ ] **Step 4: Run and see them pass.**
- [ ] **Step 5: Commit** `feat: add stacks, boxes, images and page breaks`

---

### Task 10: Column widths and rows

**Files:**
- Create: `src/Folikon.Layout/Columns/{ColumnWidths,RowBlock}.cs`
- Test: `tests/Folikon.Layout.Tests/Columns/{ColumnWidthsTests,RowTests}.cs`

**Interfaces:**
- Produces: `abstract record ColumnWidth` with `Fixed(double Points)`, `Share(double Weight)`, `Content()`;
  `static double[] ColumnWidths.Solve(IReadOnlyList<ColumnWidth> columns, IReadOnlyList<WidthNeeds> needs, double available, string description)`;
  `RowBlock(IReadOnlyList<RowItem> items, double gap)`, `RowItem(ColumnWidth Width, Block Content, VerticalAlignment Alignment = Top)`.

- [ ] **Step 1: Write the failing tests** for `Solve`, with needs as (Least, Comfortable, Full):

  | Columns | Available | Result |
  |---|---|---|
  | Fixed 100, Share 1, Share 3 | 500 | 100, 100, 300 |
  | Content (10, 40, 100), Content (10, 60, 200) | 600 | 200, 400 |
  | same | 200 | 70, 130 |
  | same | 60 | 25, 35 |
  | same | 15 | `DocumentException`: needs 20 points, has 15 |
  | Content (10, 40, 100), Share 1 with (10, 60, 200) | 300 | 100, 200 |
  | same | 130 | 49, 81 |

  And for rows: `Items_continue_side_by_side_on_the_next_page` (heights 100 and 30, space 60: the second item is not repeated). `Items_are_read_one_after_the_other`: the structure has one `Div` per item, in order, also when both continue on page 2. `Vertical_alignment` places a block of 20 in a row of 50 at 0, 15 or 30.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement `Solve`.** Fixed columns first. If content columns can have their full width and every share column its comfortable width, share columns divide what is left by weight; without share columns, what is left is divided in proportion to the full widths. Otherwise treat share columns as content: start from the comfortable widths (or the least widths, if those do not fit) and divide what is left in proportion to what each still lacks. If even the full widths leave something over, divide that in proportion to the full widths.
- [ ] **Step 4: Implement `RowBlock`,** then run and see all pass.
- [ ] **Step 5: Commit** `feat: add rows of columns`

---

### Task 11: Tables

**Files:**
- Create: `src/Folikon.Layout/Columns/TableBlock.cs`
- Test: `tests/Folikon.Layout.Tests/Columns/TableTests.cs`, `tests/Folikon.Conformance.Tests/AwkwardDocuments.cs`

**Interfaces:**
- Produces:
  ```csharp
  internal sealed record TableCell(Block Content, int ColumnSpan = 1, int RowSpan = 1, HeaderScope? Header = null, VerticalAlignment Alignment = Top, RgbColor? Background = null);
  internal sealed record TableRow(IReadOnlyList<TableCell> Cells);
  internal interface IRowSource { int Count { get; } TableRow this[int index] { get; } }   // rows are made when needed, not kept
  internal sealed record TableStyle(Edges CellPadding, RgbColor? HeaderBackground, double HeaderLine, double RowLine, RgbColor LineColor, RgbColor? AlternateBackground);
  internal sealed class TableBlock(IReadOnlyList<ColumnWidth> columns, IReadOnlyList<TableRow> header, IRowSource body, IReadOnlyList<TableRow> footer, TableStyle style) : Block
  ```

- [ ] **Step 1: Write the failing tests**
  - `The_header_repeats_on_every_page_but_is_read_once`: 100 rows; every page shows it; the structure has one `THead`; repeats are decoration.
  - `Rows_stay_whole_unless_taller_than_a_page`. A header is never alone at the bottom: it needs room for the first row.
  - `Totals_stay_with_the_last_row`: footer rows never stand alone on a page.
  - `Cells_can_span_columns_and_rows`: positions and sizes; rows connected by a span stay together; a spanning cell that needs 200 over two columns with a full width of 50 each gives both 100.
  - **Review Focus 2:** `Empty_cells_keep_their_place`: rows with empty content have the same cell positions and number of `TD` as full rows.
  - **Review Focus 3:** `Amounts_are_never_broken`: a column of `breaksWords: false` cells gets their full width before text columns get more than their least; if amounts alone do not fit, `DocumentException` names the table and the width it needs.
  - `Refuses_a_table_that_cannot_be_read_aloud`: no header cell at all, or rows whose spans do not add up to the number of columns, throws `DocumentException` with the row number.
  - `Long_tables_do_not_keep_their_rows`: 20,000 rows from a source that counts live rows through `WeakReference`: never more than 500 alive after a collection.
  - Awkward documents `long-table` (with spans, totals and a row taller than a page) and `row-headers` pass both standards.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement.** Column widths are solved once for all rows. A spanning cell's missing width is divided evenly over its columns that are not fixed. A row's structure is added just before it is first drawn; the table's own element is added with the rest of the tree.
- [ ] **Step 4: Run and see them pass.**
- [ ] **Step 5: Commit** `feat: add tables`

---

### Task 12: Pages, headers, footers and page numbers

**Files:**
- Create: `src/Folikon.Layout/Pages/{PageTemplate,DocumentLayout}.cs`
- Test: `tests/Folikon.Layout.Tests/Pages/{DocumentLayoutTests,NothingIsLostTests}.cs`

**Interfaces:**
- Produces:
  ```csharp
  internal sealed record PageTemplate(double Width, double Height, Edges Margins, Block? Header, Block? FirstHeader, Block? Footer, double Gap, bool ShowOutlines = false);
  internal sealed class DocumentLayout(Block body, PageTemplate template, LayoutContext context)
  {
      int CountPages();
      void Write(DocumentWriter writer);                              // flushes after every page
      Task WriteAsync(DocumentWriter writer, CancellationToken ct);
  }
  ```

- [ ] **Step 1: Write the failing tests**
  - `Page_numbers_know_the_total`: `"Seite 1 von 12"` to `"Seite 12 von 12"`, as `Footer` decoration; not read aloud.
  - `Counts_again_if_the_total_makes_a_footer_taller`: a footer so narrow that `9` fits on one line and `10` does not: the total shown is right. After 5 attempts without a stable result: `DocumentException`.
  - `The_first_page_can_have_its_own_header`. Header and footer reduce the space of the body only on their own pages.
  - `Refuses_headers_that_leave_no_room`: less than 36 points for the body throws `DocumentException` with all sizes.
  - `Heading_errors_come_before_anything_is_sent`: a skipped level on page 50 throws and the stream is empty.
  - `Sends_pages_as_they_are_finished`, with `Write` and `WriteAsync` giving identical bytes; cancelling stops between pages.
  - `Outlines_show_every_block` when `ShowOutlines` is on, as decoration.
  - **Review Focus 4:** `Nothing_is_lost`: 150 random documents (seed 1 to 150) from paragraphs, headings, boxes, rows and tables with unique words, on pages from 100 × 100 to A4. PdfPig finds every word exactly once in body content and inside the margins, and following the structure tree gives the words in their original order. At most 60 seconds in total; run in 6 parallel parts.
  - `Rows_that_end_exactly_at_the_bottom`: row heights that divide the page height exactly give exactly `rows / rowsPerPage` pages.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement.** If nothing shows the total, draw directly. Otherwise first count without drawing, assuming the total is 9; count again only if a header or footer with the real total has another height. `AddStructure` for the whole body comes before the first page is drawn. Compare heights with a tolerance of 0.001 points.
- [ ] **Step 4: Run and see them pass.**
- [ ] **Step 5: Commit** `feat: add pages, headers, footers and page numbers`

---

### Task 13: The public API and the package

**Files:**
- Create: `src/Folikon/` with `Pdf.cs`, `PdfDocument.cs`, `Builders/*.cs`, `Theme.cs`, `Length.cs`, `Color.cs`, `FontFamily.cs`, `ImageSource.cs`; `tests/Folikon.Tests/`; `eng/check-package.ps1`
- Modify: `Folikon.slnx`, `README.md`
- Test: `tests/Folikon.Tests/{DocumentTests,TableTests,SavingTests,LengthTests}.cs`

**Interfaces:**
- Produces (all with XML documentation; `with` marks what can be chained on the result):
  ```csharp
  public static class Pdf { public static PdfDocument Create(Action<DocumentBuilder> build); }
  public sealed class PdfDocument
  { Save(string path); Save(Stream stream); SaveAsync(string path, CancellationToken ct = default); SaveAsync(Stream, …); byte[] ToArray(); IReadOnlyList<Diagnostic> Warnings; }

  public readonly record struct Length(double Points)   // implicit from double (points); +, −; 40.Mm, 2.5.Cm, 1.Inch, 12.Pt
  public readonly record struct Color(byte R, byte G, byte B)   // FromHex("#1F4E79")
  public sealed record PageSize(Length Width, Length Height)    // A3, A4, A5, Letter, Landscape()
  public sealed class FontFamily   // FromFiles(regular, bold, italic, boldItalic), FromBytes(…), BuiltIn
  public sealed class ImageSource  // FromFile, FromBytes, FromStream
  public sealed record Theme { FontFamily Font; IReadOnlyList<FontFamily> Fallbacks; double TextSize; double LineHeight; Color Text, Muted, Accent, Lines, TableHeader; Length ParagraphSpacing; }

  public class ContainerBuilder
  { Formats Format;   // public class Formats: Number, Money, Percent, Date, LongDate, as in CultureFormat
    Heading(string text, int level = 1); Paragraph(string? text); Paragraph(Action<TextBuilder>);
    Row(Action<RowBuilder>, Length? gap = null); Box(Action<ContainerBuilder>); Image(string path, string alt); Image(ImageSource, string alt); DecorativeImage(…);
    Table<T>(IEnumerable<T> rows, Action<TableBuilder<T>>); Table(Action<FreeTableBuilder>); Line(); Space(Length); PageBreak(); KeepTogether(Action<ContainerBuilder>); PageNumbers(string format); }
  public sealed class DocumentBuilder : ContainerBuilder
  { Title, Author, Subject, Keywords, Culture, Created, Theme, Page(PageSize), Margins(…), Header, FirstPageHeader, Footer, ReplaceMissingCharacters(), ShowOutlines() }
  // TextBuilder: Text(string? text) and LineBreak(); Bold Italic Size Color Language change the last text added
  // RowBuilder: Item(content) and Share(double weight, content) divide the width, Item(Length width, content), Fit(content); with AlignMiddle AlignBottom
  // Paragraph with: Bold Italic Size Color Language AlignLeft AlignCenter AlignRight SpaceAfter KeepWithNext
  // Box with: Padding Background Border Width AlignCenter AlignRight;  Image with: Width Height AlignCenter AlignRight
  // TableBuilder<T>: Column(string header, Func<T, object?> value) with Width(Length) Share(double) AlignRight AlignCenter Bold
  //                  AsNumber(int decimals) AsMoney(string currency) AsPercent(int decimals) AsDate(); Total(string label, params object?[] values)
  //                  The values of a total go under the last columns and are formatted like them; the label takes the columns before.
  // FreeTableBuilder: Columns(params ColumnSize[]) HeaderRow(…) Row(…) TotalRow(…); cells with Span(columns, rows) RowHeader() Background
  ```
- `Diagnostic` becomes public.

- [ ] **Step 1: Write the failing tests**
  - `The_example_in_the_readme_works`: the README's code is the test's code (compared by the test), and its PDF contains the expected text.
  - `Says_what_is_missing`: no title, no culture, no content, `Format` used before `Culture`, `Image` with empty `alt`: each `DocumentException` names the method to call.
  - **Review Focus 2:** `Missing_data_leaves_empty_places`: `null` cells of every column kind, `Paragraph(null)`, and a table without rows (shows its header) all work.
  - `Formats_columns_by_kind`: money and numbers are right-aligned, use the document's culture and never break; `AsMoney` on a text column throws `DocumentException` naming the column and row.
  - `Reads_the_rows_once`: an `IEnumerable` that throws on its second enumeration works, also with page totals.
  - `Settings_apply_whatever_their_order`: `Theme` and `Culture` after the content give the same bytes as before it.
  - **Review Focus 5:** `A_failed_save_leaves_the_old_file_alone`: an error on page 3 leaves the existing file unchanged and no other file in the folder. A successful save replaces it.
  - `The_same_document_can_be_saved_twice` with identical bytes, and on 8 threads at once.
  - `Length` values: `25.4.Mm` is 72 points, `2.54.Cm`, `1.Inch`, `72.Pt` too.
  - `Reusable_parts_are_ordinary_methods`: a `static void Address(ContainerBuilder c, …)` used in header and body.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement.** Builders only collect settings; the block tree is made when saving starts. `Save(path)` writes to a temporary file in the same folder and then moves it. Default theme: Noto Sans 10 pt, line height 1.4; headings 20, 14, 12, 11, 10, 10 pt bold with 18, 14, 12, 10, 8, 8 pt before and 6 pt after; paragraphs 8 pt after; cell padding 4 and 6 pt; table header bold on `#F2F4F7` with a 0.75 pt line `#98A2B3`; row lines 0.5 pt `#E4E7EC`; footer 8 pt in `#667085`; accent `#1F4E79` for level 1 headings; A4 with 20 mm margins.
- [ ] **Step 4: Package.** `src/Folikon/Folikon.csproj` is packable and refers to the other two projects with `PrivateAssets="all"`. This target puts their assemblies into the package (tried on 27 December 2026):
  ```xml
  <TargetsForTfmSpecificBuildOutput>$(TargetsForTfmSpecificBuildOutput);AddParts</TargetsForTfmSpecificBuildOutput>
  <Target Name="AddParts" DependsOnTargets="ResolveReferences">
    <ItemGroup><BuildOutputInPackage Include="@(ReferenceCopyLocalPaths->WithMetadataValue('ReferenceSourceTarget', 'ProjectReference'))" /></ItemGroup>
  </Target>
  ```
  Include the README, `THIRD-PARTY-NOTICES.md` and the licence expression `MIT`. `eng/check-package.ps1` packs to `artifacts/packages`, checks that the package holds exactly three assemblies with documentation for `Folikon` and no dependencies, then builds and runs a new console project that uses only the package and writes a PDF. Nothing is published.
- [ ] **Step 5: Run all tests and `pwsh eng/check-package.ps1`; see them pass.**
- [ ] **Step 6: Commit** `feat: add the public API and package`

---

### Task 14: The invoice, approved pictures and the final checks

**Files:**
- Create: `tests/Shared/InvoiceSample.cs`, `tests/Folikon.Conformance.Tests/{ApprovedPictureTests.cs,Approved/*.png}`
- Modify: `tests/Folikon.Smoke`, `tests/Folikon.Conformance.Tests/ConformanceTests.cs`, `tests/Folikon.Core.Tests/Documents/MemoryTests.cs`, `.github/workflows/ci.yml`, `README.md`

**Interfaces:**
- Produces: `InvoiceSample.German(int lines)` and `InvoiceSample.French(int lines)`, both `PdfDocument`s written with the public API only. They have a logo, address block, line table, tax summary, totals, payment terms, and a footer with bank details and page numbers.

- [ ] **Step 1: Write the failing tests**
  - `Invoices_pass_both_standards`: German with 5 and 60 lines, French with 300 lines.
  - `Pages_look_as_approved`: all pages of the 5- and 60-line invoices and pages 1 and 2 of the French one, rendered with PDFium at 108 dpi. At most 0.2 % of the pixels may differ by more than 40 of 255. On failure the actual picture and a difference picture are saved and named in the message. `FOLIKON_APPROVE=1` writes the approved pictures.
  - `Totals_on_the_page_are_the_totals_of_the_lines`, read back with PdfPig.
  - `A_thousand_page_table_is_streamed`: 45,000 rows with 5 columns; never more than 1 MB waits to be sent; at most 60 seconds in a Debug build.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Write the samples.** Approve the pictures only after looking at every one: alignment of amounts, spacing, page breaks, repeated header, no text near the edge.
- [ ] **Step 4: Run every check in parallel:** core, layout and API tests in both culture modes, conformance, `eng/check-platforms.ps1` (now including the invoices), `eng/check-package.ps1`. Expected: all pass, 5 of 5 platforms identical.
- [ ] **Step 5: By hand:** open the three invoices in Adobe Acrobat and compare them with the approved pictures. Measure the 1,000-page table in Release and note time and memory for stage 5.
- [ ] **Step 6: Update the README** with a short start guide, the picture of an invoice, and the remaining gaps. Add the new test projects to CI.
- [ ] **Step 7: Commit** `feat: add sample invoices with approved pictures`

---

## Not in this stage

- Contents, bookmarks, lists, links, SVG, mixed page sizes, page backgrounds and finding installed fonts by name: stage 4.
- The invoice model, its XML and the ready-made invoice design: stage 3. The design is agreed with the owner from mockups first.
- Letter forms of variable fonts that depend on the style, fewer allocations when drawing, comparison with QuestPDF: stage 5.
