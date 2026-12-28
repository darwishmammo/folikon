# Folikon Stage 5 (Release 1.0) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Folikon is ready to be published as 1.0: fast, documented, with examples that run, and with an API that does not have to change afterwards.

**Architecture:** The speed work removes repeated work in three places: numbers and names are written as bytes instead of strings, letters and table cells are measured once, and long documents no longer wait for their end (page totals are filled in later, finished table rows are written at once). The API is then frozen by a test that compares it with an approved list. Every code sample in the documentation is compiled and run by the tests. A release workflow publishes only after the owner approves it.

**Tech Stack:** C# 14 on .NET 10, xUnit v3, veraPDF 1.30.4, Mustang 2.27.0, PDFium (tests), MigraDoc 6.2.4 (measuring only), GitHub Actions, NuGet trusted publishing.

**Spec:** `docs/superpowers/specs/2026-12-27-folikon-v1-design.md`

## Worth the owner's attention

1. **No comparison with QuestPDF.** The design asks for one, with published results. Since 6 July 2026, the QuestPDF licence (version 3.0, "License Restrictions", point 4) forbids using it "primarily to develop, market, distribute, or operate a library […] whose primary purpose is general-purpose PDF generation and that competes with QuestPDF". This plan compares Folikon with MigraDoc 6.2.4 and sets goals of its own. The alternative is that you ask QuestPDF for written permission. Task 1 changes the design accordingly.
2. **PDFsharp and MigraDoc have left the MIT licence too:** from version 6.5.0 they are AGPL or paid. 6.2.4 is the last MIT version. This makes "MIT, permanently" worth more, and harder to take back.
3. **A GitHub repository early** would help. macOS has never been tested, and GitHub's Mac computers can do it, including pictures made with the engine of Apple's Preview. It can be private at first. Without one, everything in this plan still works, but macOS stays unchecked.
4. **These parts of the API change now, because later they cannot:** see [API changes](#api-changes). Programs that use the preview may need small corrections.
5. **The stage ends with `1.0.0-rc.1`,** not with 1.0.0. I recommend publishing this version first. If nobody finds a serious problem within a few weeks, the same code becomes 1.0.0.
6. **Two free programs for checks on your computer:** PAC 2026 (accessibility) and NVDA (screen reader, as a portable copy). Both open windows for about ten minutes. I download and start them only after you agree, and never while you play.
7. **The package needs a small icon.** You choose from three drafts in Task 10.

## Where we stand

Measured on 28 December 2026 in Release on the owner's computer (8 cores), with throwaway programs. The document is an address, a heading, a table with five columns, and "Seite 1 von 5" at the bottom. Folikon writes PDF/A-3a and PDF/UA-1. MigraDoc writes a plain PDF without tags.

| | Folikon today | MigraDoc 6.2.4 | Goal |
|---|---|---|---|
| 10 rows, one page | 9–10 ms, 2.6 MB allocated | 6.0–6.4 ms, 2.2 MB | at most 6 ms |
| 300 rows, 11 pages | 120–160 ms, 53 MB | 130–135 ms, 28 MB | at most 80 ms |
| 34,000 rows, 1,134 pages | 8.0 s, 8.1 GB, peak 260 MB | 59 s, peak 913 MB | at most 5 s, peak 150 MB |

A goal that is missed after Task 6 does not stop the plan. The numbers are published as they are.

**What costs the time:** Pauses for garbage collection are only 16 % of it. The rest is spread out. The shares overlap, and those of the profiler are rough, because it can only look at certain places in the code:

| Finding | Share | Task |
|---|---|---|
| The whole document is laid out twice if the footer shows the number of pages | about 20 % of the time | 5 |
| `PdfName.Escape` builds a string for every name such as `/Type` | 11 % of the memory | 2 |
| `EmbeddedFont.Encode`, `StoredText` and `GlyphWriter` make an object for each letter | about 15 % of the time, 18 % of the memory | 2 |
| Each group of objects creates two SHA-256 objects that nobody needs or releases | up to 9 % of the time | 2 |
| Every letter of a paragraph is shaped again on its own, to know its width at the end of a line | part of measuring the columns, which takes about 21 % of the time | 3 |
| Table rows are read and arranged with many small lists | about 20–40 % of the time | 4 |
| The tags of all pages stay in memory until the end: 800,000 objects are alive there, 67 MB for 20,000 rows | most of what grows with the length | 6 |

A first try of the simplest changes for Tasks 2 and 3 gave files with the same bytes, 37 % fewer allocations and 15–20 % less time.

## API changes

| Today | In 1.0 | Why now |
|---|---|---|
| `Table`, `Row`, `Section`, `ListBuilder.Item`, and `FreeTableBuilder.{Columns, HeaderRow, Row, SubtotalRow, TotalRow}` return nothing | They return their builder, as `List` and `Box` do. The rows of a free table return `FreeRowBuilder`. | Adding a return value later breaks programs that are already compiled |
| Anybody can create a `Diagnostic` or an `InvoiceProblem`, and take it apart by position | Only Folikon creates them. The properties stay. | A new property, such as the page number, would change the constructor |
| A table of contents lists the headings after it, and is refused if there are none | If no heading follows, it lists those before it, without its own title | French reports have it at the end, and behaviour cannot change after 1.0 |

`Space`, `PageBreak` and `KeepTogether` keep returning nothing: there is nothing to set.

## Global Constraints

- Everything in the Global Constraints of stages 1 to 4 still applies: `net10.0`, no NuGet packages in `src`, warnings as errors, AOT compatible, no machine culture, no static mutable state, identical bytes on every system, and error messages that say what is wrong, where, and how to fix it.
- **Tasks 2 to 4 change no byte of any file.** The 12 checksums of `tests/Folikon.Smoke` stay as they are in Task 1.
- Tasks 5 and 6 may change bytes, but not the look, the text or the order of reading.
- `Folikon.EInvoice` keeps using only the public API of `Folikon`.
- QuestPDF is not installed, run or mentioned in measurements. PDFsharp and MigraDoc are never used above 6.2.4.
- Nothing is pushed, published or uploaded without the owner's word for it.

## Review Focus

1. **Page totals that need more room than expected:** "Seite 10 von 1000" in a narrow or centred footer, or in a header with several lines. The numbers and places must be right on every page. Test in Task 5.
2. **A table row over three pages, followed by more rows:** each cell is in the structure once, with all of its text in the right order. Test in Task 6.
3. **One `PdfDocument` saved by several threads at the same time,** with the new caches: every result has the same bytes. Test in Task 3.
4. **Letters at the end of a line whose width depends on more than the letter:** a fallback font, a ligature, an accent made of two characters, another size or language in the same line. Test in Task 3.
5. **An error in the middle of an answer to a browser:** the reader must not get half a PDF that looks like a success. Test in Task 9.

## File Structure

```
eng/Speed/                      Program.cs, Speed.csproj (Folikon and MigraDoc 6.2.4), not part of the solution
eng/check-speed.ps1             runs every document in a process of its own and prints the table
src/Folikon.Core/Objects/       PdfOutput, PdfNumbers, PdfText: write bytes directly
src/Folikon.Core/Documents/     EmbeddedFont, GlyphWriter, LaterDrawing (new), DocumentWriter, StructureElement, PageCanvas
src/Folikon.Core/Text/          TextPreparer, OpenTypeShaper, ITextShaper (ShapedRun with an array)
src/Folikon.Layout/             LayoutContext (widths of letters), Text/LineBuilder, Columns/{RowGroup,TableBlock}, Pages/DocumentLayout
docs/guide/                     one page for each topic; docs/{messages,versions,speed,checks-1.0}.md
examples/                       Invoice, OwnInvoiceDesign, Report, WebApi
tests/Folikon.Tests/Api/        ApiTests.cs, Folikon.txt, Folikon.EInvoice.txt (approved lists)
tests/Folikon.Tests/Docs/       the code of the documentation, compiled and run
.github/workflows/release.yml   CHANGELOG.md, SECURITY.md, CONTRIBUTING.md
```

Work on branch `stage-5-release`, created from `main`. Commit this plan first.

---

### Task 1: Measure

**Files:**
- Create: `eng/Speed/{Program.cs,Speed.csproj}`, `eng/check-speed.ps1`, `tests/Folikon.Tests/SpeedTests.cs`
- Modify: `docs/superpowers/specs/2026-12-27-folikon-v1-design.md`

**Interfaces:**
- Produces: `pwsh eng/check-speed.ps1 [-Only folikon]`, which prints the table of "Where we stand" and writes `artifacts/speed.json`; `artifacts/baseline/hashes.txt` with the 12 checksums; `artifacts/baseline/reading/<sample>.txt` with tags and text of each sample.

- [ ] **Step 1: Write `eng/Speed`.** Arguments: `folikon|migradoc <rows> <runs>`. The document is the one of "Where we stand", with a fixed creation date. It prints one JSON line: median time, allocated bytes, `GC.GetTotalPauseDuration()`, peak working set, file size, time of the first document. `check-speed.ps1` runs 10 rows × 200, 300 rows × 15 and 34,000 rows × 1, one process after the other, and stops MigraDoc after 60 s (then the table says "more than 60 s").
- [ ] **Step 2: Run it.** Expected: numbers within 20 % of "Where we stand". The whole script takes at most 2 minutes, `-Only folikon` at most 40 s.
- [ ] **Step 3: Save the baseline:** `dotnet run --project tests/Folikon.Smoke -c Release > artifacts/baseline/hashes.txt`, and the tags with their text for all samples, read with `tests/Folikon.Core.Tests/Tag.cs`.
- [ ] **Step 4: Write `SpeedTests`,** which count allocated bytes with `GC.GetAllocatedBytesForCurrentThread()` after a first document. This number hardly changes between computers, so it can fail a build.

  | Test | Measures | Limit now | Limit after Task 6 |
  |---|---|---|---|
  | `A_one_page_invoice_needs_little_memory` | bytes for 10 rows | 3.0 MB | measured + 10 %, at most 1.4 MB |
  | `Each_table_row_needs_little_memory` | (bytes for 2,000 rows − bytes for 1,000 rows) / 1,000 | 260 KB | measured + 10 %, at most 120 KB |
  | `Finished_rows_do_not_stay_in_memory` | live bytes after 5,000 rows − live bytes after 500 rows, just before the last page | 20 MB | 3 MB |

  Tasks 2 to 6 lower the limits to the measured value + 10 % in their last step.
- [ ] **Step 5: Change the design:** in "Speed and memory", replace the comparison with QuestPDF by the goals above and MigraDoc 6.2.4, with the reason and the date of the owner's approval. In "Approaches considered", add that PDFsharp is AGPL from 6.5.0.
- [ ] **Step 6: Commit** `test: measure speed and memory`

---

### Task 2: Write numbers, names and letters without detours

**Files:**
- Modify: `src/Folikon.Core/Objects/{PdfOutput,PdfNumbers,PdfText,PdfObject}.cs`, `src/Folikon.Core/Files/PdfFileWriter.cs`, `src/Folikon.Core/Documents/{EmbeddedFont,GlyphWriter,DocumentWriter}.cs`, `src/Folikon.Core/Drawing/PictureForm.cs`
- Test: `tests/Folikon.Core.Tests/Objects/{PdfOutputTests (new),PdfObjectTests}.cs`

**Interfaces:**
- Produces: `PdfOutput(bool isHashed = false)`, disposable; `void PdfOutput.WriteName(string)`, `WriteInteger(long)`, `WriteReal(double)`, `WriteHex(ReadOnlySpan<byte>)`. `EmbeddedFont.Encode(ShapedRun, GlyphSink)` calls the sink for each cluster instead of returning a list.

- [ ] **Step 1: Write the failing tests**

  | Test | Input | Expected |
  |---|---|---|
  | `Numbers_are_written_like_before` | 0, −0.0, 0.5, 1234.56789, 1e-7, 2147483647, 3e9, −3e9, 100,000 random numbers | the same bytes as `PdfReal.Format` and `PdfInteger.Format` |
  | `Names_are_written_like_before` | `Type`, `A B#/é`, an empty name, 200 letters | the same bytes as `PdfName.Escape` |
  | `Only_the_file_itself_is_hashed` | `new PdfOutput().FinishHash()` | `InvalidOperationException` |
  | `Writing_a_dictionary_allocates_nothing` | a dictionary with 5 names and 5 numbers, written 1,000 times into an output with room | 0 bytes allocated |

- [ ] **Step 2: Run** `dotnet test --project tests/Folikon.Core.Tests`. Expected: FAIL, the methods do not exist.
- [ ] **Step 3: Implement.** Numbers with `Utf8Formatter`/`TryFormat` into the span of the output, with the rounding that `PdfReal.Format` has. A name without special characters is copied as ASCII. `StoredText` returns a shared string for each ASCII character. `GlyphWriter` writes `[<0041>-20<0042>]TJ` directly.
- [ ] **Step 4: Run all test projects and compare the checksums.** Run: `dotnet run --project tests/Folikon.Smoke -c Release | diff - artifacts/baseline/hashes.txt`. Expected: no difference.
- [ ] **Step 5: Measure** with `check-speed.ps1 -Only folikon`, lower the limits in `SpeedTests`. Expected: at least 20 % fewer allocations.
- [ ] **Step 6: Commit** `perf: write PDF objects without intermediate strings`

---

### Task 3: Measure each letter once

**Files:**
- Modify: `src/Folikon.Layout/{LayoutContext.cs,Text/LineBuilder.cs}`, `src/Folikon.Core/Text/{TextPreparer,OpenTypeShaper,ITextShaper}.cs`, `src/Folikon.Core/Fonts/Layout/{LayoutTable,GlyphBuffer}.cs`
- Test: `tests/Folikon.Layout.Tests/Text/ParagraphTests.cs`, `tests/Folikon.Tests/SavingTests.cs`

**Interfaces:**
- Produces: `double LayoutContext.WidthAlone(ReadOnlySpan<char> cluster, TextStyle style)`, remembered for each font set, weight, slant and language, for size 1. `ShapedRun.Glyphs` becomes `ShapedGlyph[]`, which nobody changes after shaping.

- [ ] **Step 1: Write the failing tests**

  | Test | Input | Expected |
  |---|---|---|
  | `Letters_alone_have_the_width_that_shaping_gives` | every cluster of the 24 texts in `EuText`, in 9 and 14 points, bold and regular, each asked twice | the width of `Shape(cluster)` to 1e-9 |
  | `Letters_from_other_fonts_and_with_accents_keep_their_width` | `ﬁ` as a ligature at the end of a line; `e` + U+0301; a character that only the fallback font has; the same letter in Bulgarian and Russian | the same lines as before this task |
  | `Letters_are_shaped_once` | a paragraph of 2,000 words | the shaper is called for at most 200 single clusters (today: several thousand) |
  | `A_document_can_be_saved_by_several_threads` | one report, saved by 8 threads at once, 5 times each | 40 files with the same bytes |

- [ ] **Step 2: Run and see `Letters_are_shaped_once` fail.** The others guard what works today.
- [ ] **Step 3: Implement.** `LineBuilder` creates its list of clusters with the length of the text. `LayoutTable.GetLookup` looks before it creates a closure. `TextPreparer` tries the primary font first and only then goes through the fallbacks, without LINQ. The cache belongs to `LayoutContext`, so each saving has its own, and it is emptied at 4,096 entries.
- [ ] **Step 4: Run all test projects and compare the checksums** as in Task 2. Expected: no difference.
- [ ] **Step 5: Measure, lower the limits, commit** `perf: measure letters once`

---

### Task 4: Tables without small lists

**Files:**
- Modify: `src/Folikon.Layout/Columns/{RowGroup,TableBlock,ColumnWidths}.cs`, `src/Folikon.Layout/Text/ParagraphBlock.cs`, `src/Folikon/Builders/TableBuilder.cs`
- Test: `tests/Folikon.Layout.Tests/Columns/TableTests.cs`

**Interfaces:**
- Consumes: `LayoutContext.WidthAlone` from Task 3.
- Produces: `RowGroup.Read`, `Measure`, `LayOut` and `Divide` keep their signatures. A group of one row without spans takes a path without `covered`, `Distinct`, `Order` and `Index`.

- [ ] **Step 1: Write the test** `Simple_rows_are_laid_out_like_any_other`: 200 random tables without spans, each laid out by the short path and by the general one (forced by an internal switch that only the test sets). Expected: equal places, heights and pages. It fails until the switch exists.
- [ ] **Step 2: Implement.** Sums over column widths are calculated once per table as an array of left edges. `LaidOutRows` keeps an array of cells. The settings of a column (`ValueBlock`) are resolved once and not for each cell.
- [ ] **Step 3: Run all test projects and compare the checksums** as in Task 2. Expected: no difference.
- [ ] **Step 4: Measure, lower the limits, commit** `perf: lay out simple table rows directly`

---

### Task 5: Fill in the number of pages at the end

**Files:**
- Create: `src/Folikon.Core/Documents/LaterDrawing.cs`
- Modify: `src/Folikon.Core/Documents/{PageCanvas,DocumentWriter}.cs`, `src/Folikon.Layout/Pages/DocumentLayout.cs`
- Test: `tests/Folikon.Core.Tests/Documents/LaterDrawingTests.cs` (new), `tests/Folikon.Layout.Tests/Paging/DocumentLayoutTests.cs`, `tests/Folikon.Conformance.Tests/AwkwardDocuments.cs`

**Interfaces:**
- Produces: `LaterDrawing PageCanvas.ReserveDecoration(DecorationKind kind)`, which writes `/Artifact <<…>> BDC /L1 Do EMC` and reserves a form XObject of the size of the page; `void DocumentWriter.Draw(LaterDrawing place, Action<PageCanvas> draw)`, allowed once and before `Finish`. A place that is never drawn is a bug and throws `InvalidOperationException`.

- [ ] **Step 1: Write the failing tests**

  | Test | Input | Expected |
  |---|---|---|
  | `Decoration_can_be_drawn_after_later_pages` | reserve on page 1, draw after page 3 | page 1 shows it; it has no tags; `Resources` is there |
  | `Drawing_into_a_place_twice_or_never_is_an_error` | twice; never | both name the page |
  | `Page_totals_do_not_need_a_second_layout` | 200 pages with "Seite {0} von {1}" in the footer; a body block that counts how often it is placed | each block is placed once |
  | `Page_totals_are_right_in_every_place` | totals of 9, 10, 99, 100 and 1,000 pages; footer left, centred and right; header of two lines; a section with its own footer; a different first header | on each page the text and the place of every letter are the same as with the old way |
  | `A_total_that_changes_the_height_is_counted_first` | a footer so narrow that "Seite 10 von 100" needs two lines | the same pages as today |
  | `A_total_in_the_text_is_counted_first` | `PageNumbers` in the body | the same pages as today |

- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement.** Before the first page, header and footer of each template are laid out with a total of 1 and of 99,999. If the heights are equal, the page reserves the place, and `DocumentLayout` draws them when the total is known, with the page number of each page. Otherwise, and if the body or a table of contents needs numbers, pages are counted first as today.
- [ ] **Step 4: Compare with the baseline:** tags and text of all samples are equal to `artifacts/baseline/reading`, the approved pictures pass, and `Folikon.Conformance.Tests` passes with a new awkward document `later-totals` (100 pages, three templates).
- [ ] **Step 5: Measure, lower the limits, commit** `perf: fill in the number of pages at the end`

---

### Task 6: Write finished table rows at once

**Files:**
- Modify: `src/Folikon.Core/Documents/{StructureElement,DocumentWriter}.cs`, `src/Folikon.Layout/Columns/{TableBlock,RowGroup}.cs`
- Test: `tests/Folikon.Core.Tests/Documents/StructureTests.cs`, `tests/Folikon.Layout.Tests/Columns/TableTests.cs`

**Interfaces:**
- Produces: `void StructureElement.Close()`: nothing is added to this element or anything in it any more. It throws `InvalidOperationException` if there is a heading or a figure inside, because their order and descriptions are checked at the end. `StructureElement.Reference` is reserved when first needed and replaces the dictionary in `WriteStructure`.

- [ ] **Step 1: Write the failing tests**

  | Test | Input | Expected |
  |---|---|---|
  | `Closed_elements_are_written_with_their_page` | 3 pages, a row closed on page 1 | its objects are in the bytes sent before page 3 begins; the tree is the same as without closing |
  | `Adding_to_a_closed_element_is_an_error` | `AddChild`, `AddContent` after `Close` | `InvalidOperationException` |
  | `Rows_over_three_pages_stay_one_row` | a row with 150 lines in one of three cells, then 10 more rows | one `TR` with three `TD`; the text of each cell once and in order; the next rows after it |
  | `Tables_have_the_same_structure_as_before` | 40 random tables of `AwkwardDocuments`, with and without `Close` | equal tags and text |

- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement.** `RowGroup` closes its rows after the last part of the group is drawn, only for rows that are made on demand (`TableBuilder<T>`), which cannot contain headings or pictures. `EndPage` writes the array of owners of the page and all closed elements, and the parent keeps only their references.
- [ ] **Step 4: Compare with the baseline** as in Task 5.
- [ ] **Step 5: Measure everything.** Run: `pwsh eng/check-speed.ps1`. Compare with the goals, set the final limits of `SpeedTests`, and note the numbers for Task 12.
- [ ] **Step 6: Commit** `perf: write finished table rows at once`

---

### Task 7: An API that can stay

**Files:**
- Create: `tests/Folikon.Tests/Api/{ApiTests.cs,Folikon.txt,Folikon.EInvoice.txt}`, `docs/versions.md`
- Modify: `src/Folikon/Builders/{ContainerBuilder,DocumentBuilder,ListBuilder,FreeTableBuilder,ContentsBuilder}.cs`, `src/Folikon/AnchorList.cs`, `src/Folikon.Core/Diagnostic.cs`, `src/Folikon.EInvoice/InvoiceProblem.cs`, `src/Folikon.Layout/Blocks/{ListBlock,ContentsBlock}.cs`
- Test: `tests/Folikon.Tests/{ContentsTests,TableTests,ListTests}.cs`

**Interfaces:**
- Produces: `TableBuilder<T> Table<T>(…)`, `FreeTableBuilder Table(…)`, `RowBuilder Row(…)`, `SectionBuilder Section(…)`, `ListBuilder ListBuilder.Item(…)`, `FreeTableBuilder FreeTableBuilder.Columns(…)`, `FreeRowBuilder FreeTableBuilder.{HeaderRow,Row,SubtotalRow,TotalRow}(…)`.

- [ ] **Step 1: Write the failing tests**

  | Test | Input | Expected |
  |---|---|---|
  | `The_api_is_the_approved_one` | all public types and members of both packages, with parameter names, default values, `init`, nullability and obsolete marks | equal to the two text files; the error shows the lines that differ and says how to approve them (`FOLIKON_APPROVE_API=1`) |
  | `Builders_can_be_changed_after_the_call` | `doc.Table(…)` and `Row(…)`, changed through the returned value | the change is in the file |
  | `Results_cannot_be_created_or_taken_apart` | reflection on `Diagnostic` and `InvoiceProblem` | no public constructor, no `Deconstruct` |
  | `Contents_at_the_end_list_everything_before` | headings A, B, "Table des matières", contents | A and B with the right pages, without the title itself; with a heading after it, the contents list only what follows, as today |
  | `The_first_line_is_level_with_the_dot` | list items that begin with a table, a box and an image | table and box: the baseline of the dot is the first baseline inside; image: the top of the dot's line is the top of the image |

- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement.** Changes through a returned builder count until the document is saved for the first time. After that they throw `InvalidOperationException`, as the builders do today outside of their action.
- [ ] **Step 4: Read the approved lists from top to bottom** and write down for each public type whether its name, its defaults and its errors can stay for years. Anything else that cannot be changed later is corrected in this task, with a ruling in the ledger. New features are not added.
- [ ] **Step 5: Write `docs/versions.md`:** semantic versions; what counts as breaking (members, defaults, exceptions that are thrown); what does not (bytes of files, texts of messages, new warnings, small changes of the look); .NET versions; how long 1.x gets corrections; that `Folikon.EInvoice` follows the format of Factur-X with minor versions.
- [ ] **Step 6: Run all test projects, commit** `feat!: settle the public API`

---

### Task 8: Documentation

**Files:**
- Create: `docs/guide/{getting-started,text,tables,pages,images,accessibility,e-invoices,fonts,servers}.md`, `docs/messages.md`, `tests/Folikon.Tests/Docs/*.cs`, `tests/Folikon.Tests/DocsTests.cs`
- Modify: `README.md`, `src/Folikon.EInvoice/README.md`

**Interfaces:**
- Produces: every ` ```csharp ` block of the README files and of `docs/` stands, apart from indentation, in a compiled file below `tests/Folikon.Tests/Docs` or `examples`.

- [ ] **Step 1: Write the failing tests**

  | Test | Expected |
  |---|---|
  | `Every_code_sample_is_compiled` | each block is found; the error names file and line |
  | `Every_code_sample_runs` | each method in `Docs` makes a document that can be opened, without warnings unless the page is about them |
  | `Every_message_is_explained` | the codes `FOL001`, `FOL002`, `FOL010` to `FOL012` and `FOL101` to `FOL122`, found in `src`, are exactly the headings of `docs/messages.md` |
  | `Every_link_leads_somewhere` | relative links in all `.md` files, including `#headings`, exist |

- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Write the pages.** Each begins with a complete sample and the picture it makes, then explains one thing at a time. They cover:

  | Page | Must contain |
  |---|---|
  | getting-started | install, first document, saving to a file, a stream and the web, what title, culture and descriptions are for |
  | text | styles, theme, languages, links, lists |
  | tables | typed and free tables, column widths, spans, totals, page breaks |
  | pages | sizes, margins, headers and footers, sections, contents, bookmarks, backgrounds |
  | images | PNG, JPEG, SVG; what SVG support leaves out; in one sentence, how charts come from ScottPlot or OxyPlot |
  | accessibility | what Folikon guarantees; what only the author can do (descriptions, order, meaning); how to check with veraPDF and PAC |
  | e-invoices | the three ways; Germany since 2025 and France since September 2026; what is checked and what is not |
  | fonts | own fonts, fallbacks, installed fonts and why they differ, licences for embedding |
  | servers | threads, memory per page, untrusted SVG files and their limits, errors in the middle of a stream, containers without cultures |

- [ ] **Step 4: Shorten the README** to: what it is, one sample with its picture, install, what is guaranteed, links to the guide, known gaps, building. Move the rest into the guide.
- [ ] **Step 5: Run the tests, read every page once from the view of somebody new, commit** `docs: add a guide with tested samples`

---

### Task 9: Examples that run

**Files:**
- Create: `examples/{Invoice,OwnInvoiceDesign,Report,WebApi}/`, each with `Program.cs`, `<Name>Example.cs` and a project file with a `PackageReference` in a comment and a `ProjectReference` in use
- Modify: `Folikon.slnx`, `tests/Folikon.Conformance.Tests/{ConformanceTests.cs,Folikon.Conformance.Tests.csproj}`, `eng/check-package.ps1`
- Test: `tests/Folikon.Conformance.Tests/ExampleTests.cs`

**Interfaces:**
- Produces: `static class InvoiceExample { public static void Create(string folder); }`, the same for `OwnInvoiceDesignExample` and `ReportExample`; `WebApi` with `GET /invoices/{number}.pdf` and `GET /reports/{year}.pdf`.

- [ ] **Step 1: Write the failing tests**

  | Test | Expected |
  |---|---|
  | `Examples_pass_all_validators` | the files of the three console examples pass both standards; the two invoices pass Mustang; the page of the own design shows every amount of `GetTotals()` |
  | `The_web_example_sends_documents` | status 200, `application/pdf`, a file name with an umlaut in `Content-Disposition`, valid files; 20 requests at once |
  | `Errors_never_look_like_a_document` | an invoice that fails its checks: status 422 with the messages; an error on page 50 of a streamed report: the connection is cut, so that the browser reports a failed download |
  | `A_request_that_is_given_up_stops_the_work` | cancelling after the first page ends the layout |

- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Write the examples.** The invoice is built in memory (`ToArray`), the report is streamed (`SaveAsync(response.Body, cancellationToken)`), and a comment says why.
- [ ] **Step 4: Let `check-package.ps1` build the four examples against the packages** instead of the projects. Expected: `ok     4 examples work with the packages`.
- [ ] **Step 5: Commit** `docs: add examples for invoices, reports and web services`

---

### Task 10: Everything for a release

**Files:**
- Create: `.github/workflows/release.yml`, `CHANGELOG.md`, `SECURITY.md`, `CONTRIBUTING.md`, `src/icon.png`
- Modify: `.github/workflows/ci.yml`, `Directory.Build.props`, `src/Folikon/Folikon.csproj`, `src/Folikon.EInvoice/Folikon.EInvoice.csproj`, `eng/check-package.ps1`, `tests/Folikon.Smoke/Program.cs`

- [ ] **Step 1: Show the owner three drafts of the icon** as one picture (128 and 32 pixels, on white and dark). Use the chosen one. Without an answer, take the first and note it.
- [ ] **Step 2: Extend `check-package.ps1` first, and see it fail.** New expectations: `icon.png`; a symbol package with `Folikon.pdb`, `Folikon.Core.pdb`, `Folikon.Layout.pdb`, and one with `Folikon.EInvoice.pdb`; repository, licence and release notes in the `nuspec`; two builds of the same commit give assemblies with the same bytes.
- [ ] **Step 3: Set the package properties:** `IncludeSymbols` with `snupkg`, `PublishRepositoryUrl`, `EmbedUntrackedSources`, `ContinuousIntegrationBuild` on GitHub, `PackageIcon`, `PackageReleaseNotes`. The address of the repository comes from Git and is not written into any file.
- [ ] **Step 4: Extend `ci.yml`:** a job on `macos-latest` that saves all samples (`Folikon.Smoke --save <folder>`), turns the first pages into pictures with `sips -s format png`, which uses the engine of Preview, and uploads them.
- [ ] **Step 5: Write `release.yml`:** starts with a tag `v*`; runs `ci.yml` (through `workflow_call`); checks that the tag is `v` + `Version` and that `CHANGELOG.md` has this version; then a job in the environment `nuget`, which waits for the owner's approval, with `id-token: write` and `contents: write`: `dotnet pack`, `NuGet/login@v1` with `vars.NUGET_USER`, `dotnet nuget push`, and a GitHub release with the text from `CHANGELOG.md`.
- [ ] **Step 6: Check both workflows** with `docker run --rm -v "$PWD:/repo" -w /repo rhysd/actionlint:latest`. Expected: no message.
- [ ] **Step 7: Write the three files.** `SECURITY.md`: report problems privately through GitHub; files from strangers (SVG, PNG, JPEG, fonts) that cause a crash, endless work or a wrong exception count as security problems. `CONTRIBUTING.md`: how to build and test, no packages in `src`, how to approve pictures and API changes.
- [ ] **Step 8: Commit** `build: prepare releases`

---

### Task 11: Look at it like the people who use it

**Files:**
- Create: `docs/checks-1.0.md` (program, version, file, what was looked at, result, date)

The files are `einvoice-de.pdf`, `einvoice-everything.pdf`, `report.pdf`, `eu-languages-report.pdf`. Each problem that is found gets a test and a correction before the next step.

- [ ] **Step 1: PDFium and pdf.js.** Pictures of all pages with PDFium (Chrome, Edge) and with `pdfjs-dist` (Firefox) in a page of headless Chrome. Expected: no page differs by more than smoothing. This needs no window.
- [ ] **Step 2: Adobe Acrobat Reader,** if neither it nor a game is running: no error, bookmarks, links, attachments of the e-invoice.
- [ ] **Step 3: Ask the owner for PAC 2026 and NVDA** in one question that names both programs, their sources (pac.pdf-accessibility.org, nvaccess.org) and that windows open for about ten minutes. Without agreement, skip Steps 4 and 5 and say so in `docs/checks-1.0.md`.
- [ ] **Step 4: PAC 2026:** all four files. Expected: PDF/UA passes. Warnings of the WCAG check are judged one by one.
- [ ] **Step 5: NVDA** as a portable copy in the scratchpad, without sound, with a log of what it speaks, for `einvoice-de.pdf` and the first ten pages of `report.pdf` in Acrobat. Read the log: is the order right, are tables read with their headers, is the amount to pay easy to find, are pictures described? If the log does not contain the speech, ask the owner to listen to one page instead.
- [ ] **Step 6: macOS,** if there is a GitHub repository: look at the pictures of Task 10, Step 4, and at the tests.
- [ ] **Step 7: Commit** `docs: record the checks for 1.0`

---

### Task 12: The release candidate

**Files:**
- Create: `docs/speed.md`
- Modify: `Directory.Build.props` (`1.0.0-rc.1`), `CHANGELOG.md`, `README.md`, `src/Folikon.EInvoice/README.md`, `docs/superpowers/specs/2026-12-27-folikon-v1-design.md` (status)

- [ ] **Step 1: Write `docs/speed.md`** with the final table of `check-speed.ps1`, the computer, the date, how to repeat it, and what the two libraries do differently (Folikon writes tags and archive data, MigraDoc does not). State goals that were missed.
- [ ] **Step 2: Correct every number and every "in development" in both README files.** The known gaps stay honest: compare them with `docs/guide/images.md` and with what this plan has changed.
- [ ] **Step 3: Set the version and the change log** for `1.0.0-rc.1`: what Folikon can do, in ten lines, and the API changes since the preview.
- [ ] **Step 4: Run everything:** all test projects in both culture modes, `check-package.ps1`, `check-platforms.ps1`, `check-speed.ps1`. Expected: all green, equal files on 5 platforms.
- [ ] **Step 5: Commit** `feat: prepare the release candidate`

**What is left for the owner after this plan,** in this order: look up the name in TMview (classes 9 and 42), confirm the MIT licence, create the GitHub repository with an environment `nuget` that needs your approval, create the NuGet account and a trusted publishing policy (repository, `release.yml`, environment `nuget`, scope with new packages), push, and set the tag `v1.0.0-rc.1`.
