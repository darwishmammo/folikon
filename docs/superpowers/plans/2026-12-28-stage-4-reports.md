# Folikon Stage 4 (Reports) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A developer can write a long report in C#, with a table of contents, bookmarks, lists, links, charts as SVG and landscape pages, and the PDF passes PDF/A-3a and PDF/UA-1.

**Architecture:** `Folikon.Core` gains links, destinations, bookmarks, new tags, and vector drawing. An SVG reader in Core turns a file into a list of drawing steps with everything already resolved (styles, units, transforms), which is written once per document as a form XObject. `Folikon.Layout` learns in its counting pass on which page each heading ends up, and lays out a document as a sequence of sections with their own page templates. `Folikon` adds the builders.

**Tech Stack:** C# 14 on .NET 10, xUnit v3, veraPDF 1.30.4, PDFium and SkiaSharp (tests only), the SVG test files of resvg.

**Spec:** `docs/superpowers/specs/2026-12-27-folikon-v1-design.md`

## What the result looks like

```csharp
Pdf.Create(doc =>
{
    doc.Title("Umsatzbericht 2026").Culture("de-DE");
    doc.FirstPageBackground(ImageSource.FromFile("cover.svg"));
    doc.Footer(f => f.PageNumbers("Seite {0} von {1}"));

    doc.Heading("Inhalt");
    doc.TableOfContents(levels: 2);                                   // page numbers, dots, clickable
    doc.PageBreak();

    doc.Heading("Umsatz nach Region").Anchor("regionen");             // headings become bookmarks by themselves
    doc.Image("umsatz.svg", alt: "Umsatz je Region, Süd führt mit 41 %");
    doc.List(l =>
    {
        l.Item("Süd wächst weiter.");
        l.Item(i => { i.Paragraph("Nord verliert:"); i.NumberedList(n => { n.Item("Lieferzeiten"); n.Item("Preise"); }); });
    });
    doc.Paragraph(p => p.Text("Quelle: ").Text("Statistisches Amt").Link("https://www.example.org/").Text(", Details in ").Text("Anhang A").LinkTo("anhang").Text("."));

    doc.Section(s =>
    {
        s.Page(PageSize.A4.Landscape()).Margins(12.Mm);
        s.Heading("Anhang A").Anchor("anhang");
        s.Table(rows, t => { /* many columns */ });
    });
    doc.Heading("Ausblick");                                          // portrait again
}).Save("bericht.pdf");

FontFamily.Installed("Segoe UI")                                      // only if you ask for it
```

## Worth the owner's attention

1. **Text in SVG files uses the font of the document**, not the one that the file names. Charts usually name fonts such as "Segoe UI", which other computers do not have and which must not always be embedded. The labels then match the report.
2. **Bookmarks are automatic** for documents with at least two headings. The bookmark panel opens by itself only if there is a table of contents.
3. **Links in headers and footers are plain text.** PDF/UA wants every link in the reading order, but screen readers skip headers and footers. Folikon adds a warning.
4. **Not in version 1:** SVG filters, masks, patterns, markers, text on a path, and embedded HTML. Each gives a warning that names the feature.

## Global Constraints

- Everything in the Global Constraints of stages 1 to 3 still applies: `net10.0`, no NuGet packages in `src`, warnings as errors, AOT compatible, no machine culture, no static mutable state, identical bytes on every system, and error messages that say what is wrong, where, and how to fix it.
- A long report must not need all pages in memory. A document with a table of contents is laid out twice, first without drawing.
- Existing documents keep their look: the approved pictures do not change. Their bytes may change, because of bookmarks.
- `Folikon.EInvoice` keeps using only the public API of `Folikon`.
- SVG files are untrusted input: no network or file access, no unbounded memory or time, no stack overflow.

**Verified with veraPDF 1.30.4 on 28 December 2026** with a throwaway build. A link with annotation, a numbered list, a table of contents with links, bookmarks, transparency, soft masks, gradients, blend modes and form XObjects all pass both standards.

| Mistake | Caught by |
|---|---|
| Link annotation outside a `Link` element, or without `/StructParent` | veraPDF (7.18.5-1) |
| Link without `/Contents`; page without `/Tabs /S`; annotation without the print flag | veraPDF (7.18.5-2, 7.18.3-1, 6.3.2-1) |
| Something other than `LI` in `L`, or other than `TOCI` in `TOC` | veraPDF (7.2-19, 7.2-27) |
| **Link or bookmark to a place that does not exist** | **nobody; our own tests must** |
| **Link element without a reference to its annotation (`OBJR`)** | **nobody** |
| **List without `Lbl`, `LBody` or `ListNumbering`; contents entry without a link** | **nobody** |
| **Form XObject without `/Resources`** | **nobody** |

**What chart libraries write** (tried with ScottPlot 5 and OxyPlot 2): `svg defs clipPath g rect path polyline polygon ellipse text`, colours in `style` or attributes, `text-anchor`, `dominant-baseline`, `transform` on text. ScottPlot gives a position for every letter, measured for Segoe UI, with a comma at the end of the list and line breaks around the text.

**Test files:** `github.com/linebender/resvg`, `crates/resvg/tests` (MIT or Apache-2.0): about 1,440 SVG files with reference pictures in the six folders that matter here, drawn with Noto Sans, which is also our built-in font.

## Review Focus

1. **A table of contents that changes the page numbers it shows:** it grows onto a second page, or a page number gets another digit. All numbers must still be right. Test in Task 6.
2. **SVG files from real programs:** Illustrator (entities in the document type, style sheets), Inkscape, Excel, draw.io, ScottPlot, OxyPlot. They must look right or give a warning, never an error about XML. Test in Task 10.
3. **Hostile SVG files:** `use` that contains itself, a billion copies, 100,000 nested groups, entities that explode, a path with 10 million points. Test in Task 8.
4. **A long link** in a narrow table cell, over two lines and over two pages: each part can be clicked, and nothing else can. Test in Task 4.
5. **Landscape between portrait:** no blank pages, the right header width, and a section that is empty or starts with a page break. Test in Task 7.

## File Structure

```
src/Folikon.Core/
  Documents/          LinkTarget, Outline (new); StructureElement, PageCanvas, DocumentWriter
  Drawing/            VectorPath, Matrix, Paint, DrawingStep, VectorPicture, PictureWriter (form XObjects)
  Images/Svg/         SvgReader, SvgStyles (CSS), SvgValues (numbers, units, colours, transforms), SvgPath, SvgGradients, SvgText
  Fonts/InstalledFonts.cs
src/Folikon.Layout/
  Blocks/             ListBlock, ContentsBlock; ImageBlock for both kinds of pictures
  Pages/              Section, DocumentLayout (sections, headings, anchors)
  Text/               links in TextStyle.cs, LineBuilder.cs and ParagraphBlock.cs
src/Folikon/Builders/ ListBuilder, SectionBuilder
tests/assets/svg/     resvg.zip (the files that Tasks 8 to 10 use, with their reference pictures), files as real programs write them
tests/Samples/        ReportSample.cs (sample 4), LanguagesSample.cs (sample 5)
```

Work on branch `stage-4-reports`, created from `main`. Commit this plan first.

---

### Task 1: What stage 3 left open

**Files:**
- Modify: `src/Folikon.EInvoice/{Design/ModernDesign,Design/Labels,Checks/InvoiceChecks,InvoicePdf,Xml/InvoiceXmlReader}.cs`, `src/Folikon.Layout/{Blocks/StackBlock,Pages/DocumentLayout}.cs`
- Test: `tests/Folikon.EInvoice.Tests/{DesignTests,CheckTests,AttachTests}.cs`, `tests/Folikon.Layout.Tests/{Blocks/StackTests,Paging/DocumentLayoutTests}.cs`

**Interfaces:**
- Produces: `bool DocumentBuilder.HasAttachment(string name)`, public, because `Folikon.EInvoice` may only use the public API.

- [ ] **Step 1: Write the failing tests**

  | Test | Input | Expected |
  |---|---|---|
  | `Several_reasons_for_no_vat_are_numbered` | lines with reverse charge, EU supply and export | the lines show `0 % ¹`, `0 % ²`, `0 % ³`, and the reasons below start with the same signs; with one reason there is no sign |
  | `Long_words_do_not_shrink_discounts` | a discount whose reason has 200 letters without spaces | the text is at least 7 points high and divided; the amount is whole |
  | `A_vat_id_is_never_divided` | a reference of 70 letters in the details | the buyer's VAT ID is on one line |
  | `An_overpaid_invoice_shows_a_credit` | `Prepaid` 39.38 € above the total | `Guthaben`, `Crédit en votre faveur`, `Credit balance` with `39,38 €`, in the card and the last row |
  | `A_line_break_in_the_number_is_an_error` | `Number = "1\n2"` | `FOL103` from `Check()`, naming `Number` |
  | `Foreign_xml_gets_messages_that_help` | document type declaration; second invoice; unknown profile of 5,000,000 letters; profile in CDATA | "document type declaration"; "already contains an invoice"; a message below 1,000 characters; works |
  | `A_heading_does_not_stay_behind_with_a_line` | heading, `Line()`, paragraph at the end of a page | all three on the next page |
  | `Content_that_fits_on_the_second_page_waits_for_it` | first-page header of 500 points, then a box of 400 points that must stay together | page 1 has only the header, the box is on page 2, no error |

- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement.** The page is "fresh" only if no later page of the same template has more room. A second invoice is recognised by an attachment that is called `factur-x.xml` or `xrechnung.xml`.
- [ ] **Step 4: Run all test projects and see them pass.** Only the approved pictures named in Step 1 may change.
- [ ] **Step 5: Commit** `fix: close the gaps that stage 3 left`

---

### Task 2: Tags, destinations and bookmarks in Core

**Files:**
- Create: `src/Folikon.Core/Documents/{LinkTarget,Outline}.cs`
- Modify: `src/Folikon.Core/Documents/{StructureElement,PageCanvas,DocumentWriter,DocumentProperties}.cs`
- Test: `tests/Folikon.Core.Tests/Documents/{LinkTests,OutlineTests,StructureTests}.cs`, `tests/Folikon.Conformance.Tests/AwkwardDocuments.cs`

**Interfaces:**
- Produces:
  ```csharp
  internal enum StructureType { …, List, ListItem, Label, ListBody, Contents, ContentsItem, Reference, Link }   // L, LI, Lbl, LBody, TOC, TOCI, Reference, Link
  internal enum ListNumbering { None, Disc, Decimal, LowerAlpha, LowerRoman }                                  // StructureElement.Numbering
  internal abstract record LinkTarget { sealed record Web(string Uri); sealed record Place(string Name); }
  void PageCanvas.AddLink(StructureElement link, LinkTarget target, string description, double x, double y, double width, double height);
  void PageCanvas.AddDestination(string name, double y);
  internal sealed record OutlineEntry(string Title, int Level, string Destination);
  void DocumentWriter.SetOutline(IReadOnlyList<OutlineEntry> entries, bool isOpen);      // before Finish
  ```

- [ ] **Step 1: Write the failing tests**
  - `A_link_is_connected_in_every_direction`: the annotation has `/Rect` in PDF coordinates, `/F 4`, `/Border [0 0 0]`, `/Contents`, `/StructParent`; the parent tree leads from that number to the `Link` element; the element has the `OBJR` with `/Obj` and `/Pg`; the page has `/Tabs /S`.
  - `Web_links_open_the_address_and_places_the_destination`: `/A <</S /URI /URI (…)>>`, and `/Dest (name)`. Non-ASCII letters in an address are percent-encoded.
  - `Every_destination_exists`: a link or bookmark to an unknown name throws `DocumentException` from `Finish`, naming it. **No validator notices this.**
  - `Destinations_are_sorted_and_point_to_their_page`: `/Names /Dests`, `/XYZ null y null`, sorted by bytes; two with the same name throw `DocumentException`.
  - `Bookmarks_follow_the_levels`: levels 1, 2, 2, 1 give two entries, the first with two children; `/Count`, `/First`, `/Last`, `/Prev`, `/Next`, `/Parent` are right; closed below level 1; `/PageMode /UseOutlines` only with `isOpen`.
  - `Lists_state_their_numbering`: `/A <</O /List /ListNumbering /Decimal>>`.
  - Awkward document `links-and-lists`: both kinds of links, a link with two rectangles, nested lists, contents, bookmarks in three levels, on three pages; passes both standards.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement.** Keys of the parent tree are given out in the order in which pages and annotations are finished, because pages are sent before their number is known. A page without content but with links gets none for itself.
- [ ] **Step 4: Run core and conformance tests and see them pass.**
- [ ] **Step 5: Commit** `feat: write links, destinations and bookmarks`

---

### Task 3: Lists

**Files:**
- Create: `src/Folikon.Layout/Blocks/ListBlock.cs`, `src/Folikon/Builders/ListBuilder.cs`
- Modify: `src/Folikon/Builders/ContainerBuilder.cs`, `src/Folikon/Theme.cs`, `tests/Folikon.Layout.Tests/Paging/RandomDocument.cs`
- Test: `tests/Folikon.Layout.Tests/Blocks/ListTests.cs`, `tests/Folikon.Tests/ListTests.cs`

**Interfaces:**
- Consumes: the list tags of Task 2.
- Produces:
  ```csharp
  internal sealed record ListItem(Block Content, IReadOnlyList<Inline> Label);
  internal sealed class ListBlock(IReadOnlyList<ListItem> items, ListNumbering numbering, double indent, double itemSpacing) : Block;
  public enum ListStyle { Automatic, Bullets, Dashes, Numbers, Letters, Roman }
  ListBuilder ContainerBuilder.List(Action<ListBuilder> items);              // bullets
  ListBuilder ContainerBuilder.NumberedList(Action<ListBuilder> items);
  public sealed class ListBuilder { void Item(string? text);  void Item(Action<ContainerBuilder> content);  ListBuilder Style(ListStyle style);  ListBuilder StartAt(int number);  ListBuilder ItemSpacing(Length space); }
  ```
- `Automatic` depends on how deep the list is inside others of its kind: `•`, `–`, `·`, and `1.`, `a)`, `i.`. After `z)` comes `aa)`. (`◦` and `▪` are not in the built-in font.)

- [ ] **Step 1: Write the failing tests**
  - `Labels_are_right_aligned_before_the_text`: items 9 and 10: both dots end at the same place, all texts start at the same place, also the second line of a long item.
  - `Nested_lists_change_their_labels`: three levels of each kind give the labels above; a numbered list inside a bullet list starts with `1.`.
  - `Numbers_continue_where_you_say`: `StartAt(27)` with letters gives `aa)`; `StartAt(0)` throws `ArgumentOutOfRangeException`, except for `Numbers`.
  - `A_label_stays_with_its_first_line`: at the end of a page, the label is never alone; an item over two pages has its label once.
  - `Lists_are_tagged_completely`: `L` > `LI` > `Lbl` and `LBody` > `P`; nested `L` inside `LBody`; `/ListNumbering` fits the style.
  - `An_empty_list_leaves_no_trace`; an item without text shows its label.
  - Add lists to `RandomDocument`. `NothingIsLostTests` stays green for all seeds.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement.** The indent is the width of the widest label plus 0.5 of the text size, at least 1.5 of it.
- [ ] **Step 4: Run and see them pass.**
- [ ] **Step 5: Commit** `feat: add lists`

---

### Task 4: Links in text

**Files:**
- Modify: `src/Folikon.Layout/Text/{TextStyle,LineBuilder,ParagraphBlock}.cs`, `src/Folikon.Layout/LayoutContext.cs`, `src/Folikon/Builders/ParagraphBuilder.cs`, `src/Folikon/Theme.cs`
- Test: `tests/Folikon.Layout.Tests/Text/LinkTests.cs`, `tests/Folikon.Tests/LinkTests.cs`

**Interfaces:**
- Consumes: `PageCanvas.AddLink`, `AddDestination`, `LinkTarget`.
- Produces:
  ```csharp
  TextBuilder TextBuilder.Link(string address, string? description = null);   // changes the last part, like Bold()
  TextBuilder TextBuilder.LinkTo(string anchor);
  ParagraphBuilder ParagraphBuilder.Link(string address, string? description = null), .LinkTo(string anchor), .Anchor(string name);
  Color Theme.Links = #1F4E79;                                                // links are also underlined
  internal sealed class Anchor(string? name, string text, int headingLevel);  // one for each heading, and each paragraph with a name
  ```

- [ ] **Step 1: Write the failing tests**
  - **Review Focus 4:** `Each_line_of_a_link_can_be_clicked`: a link of 200 letters in a table cell 80 points wide that continues on the next page: one annotation for each line, each exactly as wide as its text and as high as the line, all in one `Link` element, no annotation without text.
  - `Links_can_be_recognised_without_colour`: the text has the colour `Theme.Links` and an underline, 5 % of the size thick, that is marked as decoration.
  - `Only_safe_addresses_are_allowed`: `https:`, `http:`, `mailto:` and `tel:` work; `javascript:alert(1)`, `file:///c:/x`, `www.example.org` and `""` throw `DocumentException`; for `www.example.org` the message suggests `https://www.example.org`.
  - `The_description_is_the_text_unless_you_give_one`: `/Contents`.
  - `Links_to_missing_anchors_are_refused_before_saving`: nothing has been written to the stream; the message names the anchor and lists similar ones. The same anchor twice is refused, too.
  - `Links_in_headers_and_footers_are_plain_text`: no annotation, warning `FOL012` once.
  - `Ligatures_at_the_edge_of_a_link_are_whole`: in `"Tref" + link("fer")` no letter is lost, and the annotation covers all of `fer`.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement.** Parts of a paragraph with the same target next to each other are one link.
- [ ] **Step 4: Run and see them pass.** Conformance: a document with all of these passes both standards.
- [ ] **Step 5: Commit** `feat: add links to websites and places in the document`

---

### Task 5: Where headings are, and bookmarks

**Files:**
- Modify: `src/Folikon.Layout/{Block,LayoutContext}.cs`, `src/Folikon.Layout/Pages/DocumentLayout.cs`, all fragments that contain others, `src/Folikon/{PdfDocument,Builders/DocumentBuilder}.cs`
- Test: `tests/Folikon.Layout.Tests/Paging/HeadingPagesTests.cs`, `tests/Folikon.Tests/BookmarkTests.cs`

**Interfaces:**
- Consumes: `Anchor` (Task 4), `OutlineEntry` and `SetOutline` (Task 2).
- Produces:
  ```csharp
  virtual IEnumerable<(Fragment Part, double X, double Y)> Fragment.Parts { get; }     // empty by default
  int? LayoutContext.PageOf(Anchor anchor);                                            // null while it is not known
  IReadOnlyList<Anchor> LayoutContext.Headings { get; }                                // in reading order
  DocumentBuilder DocumentBuilder.NoBookmarks();
  ```

- [ ] **Step 1: Write the failing tests**
  - `The_counting_pass_finds_the_page_of_every_heading`: for 60 random documents with headings in tables, columns, boxes and lists, the pages found without drawing equal those where the text really is (PdfPig).
  - `A_heading_that_moves_to_the_next_page_counts_there`: inside `KeepTogether`, and at the end of a page.
  - `Headings_become_bookmarks`: titles, levels and target heights; a heading in two styles gives its plain text; line breaks become spaces; empty headings are left out.
  - `One_heading_alone_gives_no_bookmarks`, `Bookmarks_can_be_switched_off`.
  - `Documents_without_contents_are_still_laid_out_once`: a counting block is measured once for each page, as before.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement.** `Place` must not record anything, because blocks are placed several times. After a page is accepted, its fragments are visited once.
- [ ] **Step 4: Run and see them pass**, and the memory test for long documents.
- [ ] **Step 5: Commit** `feat: turn headings into bookmarks`

---

### Task 6: Table of contents

**Files:**
- Create: `src/Folikon.Layout/Blocks/ContentsBlock.cs`
- Modify: `src/Folikon.Layout/Pages/DocumentLayout.cs`, `src/Folikon/Builders/ContainerBuilder.cs`
- Test: `tests/Folikon.Layout.Tests/Paging/ContentsTests.cs`, `tests/Folikon.Tests/ContentsTests.cs`

**Interfaces:**
- Consumes: `LayoutContext.Headings`, `PageOf`, link and contents tags.
- Produces: `internal sealed class ContentsBlock(int levels, TextStyle style, …) : Block`; `ContentsBuilder ContainerBuilder.TableOfContents(int levels = 3)` with `.Dots(bool)`, `.FirstLevelBold(bool)`.

- [ ] **Step 1: Write the failing tests**
  - `Entries_show_the_right_page`: for 40 random documents, each number in the contents equals the page on which PdfPig finds the heading.
  - **Review Focus 1:** `Contents_that_change_the_page_numbers_settle`: 70 headings, so that the contents need two pages; and a document where the contents make heading 9 move from page 9 to page 10. All numbers are right.
  - `Contents_that_never_settle_give_a_clear_error`: after 5 attempts, `DocumentException` that suggests a page break after the contents.
  - `Long_titles_wrap_before_the_page_number`: the number is on the last line of the entry; dots fill the gap, are decoration, line up below each other, and are left out if there is less than 10 points of room.
  - `Entries_are_links`: `TOC` > `TOCI` > `Reference` > `Link` with `OBJR`; clicking leads to the heading. The whole width of an entry can be clicked.
  - `Deeper_levels_are_indented_and_left_out_beyond_the_limit`.
  - `The_heading_of_the_contents_is_not_listed`: headings before the contents are left out.
  - `Contents_without_headings_are_refused`: `DocumentException` naming `doc.Heading`.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement.** If a document has contents, the whole document is counted first, with all pages assumed to have as many digits as the last count. The result settles when neither the number of pages nor the page of any heading changes.
- [ ] **Step 4: Run and see them pass.** Conformance: contents over two pages pass both standards.
- [ ] **Step 5: Commit** `feat: add a table of contents`

---

### Task 7: Sections with their own pages

**Files:**
- Create: `src/Folikon.Layout/Pages/Section.cs`, `src/Folikon/Builders/SectionBuilder.cs`
- Modify: `src/Folikon.Layout/Pages/DocumentLayout.cs`, `src/Folikon/{PdfDocument,DocumentSettings,Builders/DocumentBuilder}.cs`
- Test: `tests/Folikon.Layout.Tests/Paging/SectionTests.cs`, `tests/Folikon.Tests/SectionTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  internal sealed record Section(Block Body, PageTemplate Template);
  DocumentLayout(IReadOnlyList<Section> sections, LayoutContext context);
  void DocumentBuilder.Section(Action<SectionBuilder> content);
  public sealed class SectionBuilder : ContainerBuilder { Page(PageSize), Margins(Length), Margins(top, right, bottom, left), Header(…), Footer(…) }   // what is not set is as in the document
  ```

- [ ] **Step 1: Write the failing tests**
  - **Review Focus 5:** `Landscape_pages_between_portrait_ones`: portrait, section, portrait: sizes of the pages in order; no blank pages, also if a section is empty, starts or ends with `PageBreak()`, or two sections follow each other.
  - `Headers_and_footers_fit_the_section`: they are as wide as the content of their page; a section's own footer ends with the section.
  - `Page_numbers_continue`: `Seite 4 von 7` inside the section; contents and bookmarks point into sections.
  - `The_first_page_header_belongs_to_the_first_page_of_the_document`, also if the document starts with a section.
  - `A_section_inside_something_else_does_not_exist`: only `DocumentBuilder` has the method (checked with reflection over the public API).
  - `Margins_must_leave_room` for sections, with the size of the section's page in the message.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement.** The random documents get sections; `NothingIsLostTests` stays green.
- [ ] **Step 4: Run and see them pass.**
- [ ] **Step 5: Commit** `feat: add sections with their own page size`

---

### Task 8: Read SVG and draw shapes

**Files:**
- Create: `src/Folikon.Core/Drawing/*`, `src/Folikon.Core/Images/Svg/{SvgReader,SvgStyles,SvgValues,SvgPath}.cs`, `tests/assets/svg/resvg.zip`
- Modify: `src/Folikon.Core/Documents/{PageCanvas,DocumentWriter}.cs`, `src/Folikon.Layout/Blocks/ImageBlock.cs`, `src/Folikon/ImageSource.cs`, `THIRD-PARTY-NOTICES.md`
- Test: `tests/Folikon.Core.Tests/Images/Svg/{SvgValueTests,SvgStyleTests,HostileSvgTests}.cs`, `tests/Folikon.Conformance.Tests/SvgTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  internal sealed class VectorPicture { double Width, Height;  IReadOnlyList<DrawingStep> Steps;  string ContentHash;
      static VectorPicture Load(ReadOnlyMemory<byte> svg, Action<Diagnostic> report); }
  internal abstract record DrawingStep
  {   // nested records; everything is in the units of the picture, with all transforms applied
      Fill(VectorPath Path, Paint Paint, bool EvenOdd);
      Stroke(VectorPath Path, Paint Paint, Pen Pen, Matrix Matrix);           // the matrix also changes the shape of the pen
      Clip(IReadOnlyList<(VectorPath Path, bool EvenOdd)> Area, IReadOnlyList<DrawingStep> Content);
      Group(IReadOnlyList<DrawingStep> Content, double Opacity);
  }                                                                            // Task 10 adds Text, Task 9 Image
  internal sealed record Pen(double Width, LineCap Cap, LineJoin Join, double MiterLimit, IReadOnlyList<double> Dashes, double DashOffset);
  internal abstract record Paint { Solid(RgbColor Color, double Opacity); }    // Task 9 adds gradients
  internal readonly record struct Matrix(double A, double B, double C, double D, double E, double F);
  void PageCanvas.DrawPicture(StructureElement? figure, VectorPicture picture, double x, double y, double width, double height);
  ```
- `ImageSource.FromFile`, `FromBytes` and `FromStream` accept SVG by its content, also compressed (`.svgz`).

- [ ] **Step 1: Write the failing tests**
  - `Looks_like_the_reference`: for each selected file of the folders `shapes`, `structure` (`defs g style style-attribute svg switch symbol transform transform-origin use`) and `painting` (`color display fill fill-rule stroke stroke-dasharray stroke-dashoffset stroke-linecap stroke-linejoin stroke-miterlimit stroke-width visibility`): draw it into a page of its size, render with PDFium at the size of the reference picture, and compare on white. A file passes if at most 1 % of the pixels differ by more than 48 in a channel. Files that fail are listed in the test with a reason, such as "marker"; an entry that passes makes the test fail as well.
  - `The_comparison_notices_small_mistakes`: a rectangle moved by 3 pixels, and a missing stroke.
  - `SvgValueTests`: all forms of path data, including `M10-20.5.5`, arcs with flags without spaces (`a1 1 0 01.5.5`) and relative commands after `z`; units `px pt pc mm cm in em %`; colours `#rgb #rrggbb #rrggbbaa rgb() rgba() hsl()`, the 148 names, `currentColor`, `transparent`; lists with commas at the end.
  - `SvgStyleTests`: type, class, id, `*`, descendant and child selectors, groups, specificity, `!important`, `style` before sheets before attributes, inheritance, `inherit`. Other selectors are skipped with warning `FOL011`.
  - **Review Focus 3:** `HostileSvgTests`, each within 5 seconds and 100 MB, with an `ImageException` or a picture: `use` that contains itself, also over two steps; 30 levels of ten `use` each; 100,000 nested `g`; an entity that grows to gigabytes; an external entity; a path with 10 million points; `width="1e300"`; `NaN`; 500 copies of a real chart with 5 random bytes changed (seed 1).
  - `Nothing_is_loaded_from_elsewhere`: `href="https://…"` and `file:` give warning `FOL010` and no request.
  - `Unsupported_features_are_named_once`: `filter`, `mask`, `pattern`, `marker`, `foreignObject`, `textPath`, `script`, `animate`, `mix-blend-mode`: one warning `FOL010` for each feature and file, with its name.
  - `The_same_picture_is_stored_once`, `Pictures_keep_their_proportions`: `viewBox` with `preserveAspectRatio`; without `width` and `height`, the size of the `viewBox`; a file without any size throws `ImageException` that explains what to add.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement.** Read with `XmlReader`, `DtdProcessing.Parse`, no resolver, at most 1 million characters from entities (Illustrator needs internal entities). Limits: 1,000 levels, 1 million drawing steps, 20 million path numbers. Work without recursion or check the depth. Circles and arcs become Bézier curves. A picture is written as a form XObject with its own `/Resources`; the page gets `/Group <</S /Transparency /CS /DeviceRGB>>` if it has transparency.
- [ ] **Step 4: Run and see them pass.** Conformance: a page with several pictures passes both standards.
- [ ] **Step 5: Commit** `feat: draw SVG images`

---

### Task 9: Gradients, clipping and transparency

**Files:**
- Create: `src/Folikon.Core/Images/Svg/SvgGradients.cs`
- Modify: `src/Folikon.Core/Drawing/*`, `src/Folikon.Core/Images/Svg/SvgReader.cs`
- Test: `tests/Folikon.Conformance.Tests/SvgTests.cs`, `tests/Folikon.Core.Tests/Images/Svg/SvgGradientTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  Paint.Linear(double X1, double Y1, double X2, double Y2, IReadOnlyList<GradientStop> Stops, Matrix Matrix);
  Paint.Radial(double FocusX, double FocusY, double FocusRadius, double X, double Y, double Radius, IReadOnlyList<GradientStop> Stops, Matrix Matrix);
  internal readonly record struct GradientStop(double Offset, RgbColor Color, double Opacity);
  DrawingStep.Image(RasterImage Image, double Width, double Height, Matrix Matrix, double Opacity);
  ```
- Gradients are written as shading patterns, so that they work for fills, strokes and text.

- [ ] **Step 1: Write the failing tests**
  - `Looks_like_the_reference` for the folders `paint-servers` (without `pattern`), `masking/clipPath`, `masking/clip-rule`, `painting/opacity`, `painting/fill-opacity`, `painting/stroke-opacity`, `structure/image`.
  - `Overlapping_shapes_in_a_group_fade_together`: two overlapping red squares in a group with `opacity="0.5"` have the same colour everywhere.
  - `Transparent_stops_show_what_is_behind_them` over a green area (± 3).
  - `Pictures_inside_pictures`: PNG and JPEG as `data:` addresses work; a damaged one gives `FOL010` and the rest is drawn.
  - `Repeating_gradients_are_named`: `spreadMethod` other than `pad` gives `FOL010`.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement.** Transparent stops become a soft mask. Clipping paths of several shapes are united by drawing them into a mask only if a plain path is not enough.
- [ ] **Step 4: Run and see them pass**, with both standards.
- [ ] **Step 5: Commit** `feat: draw gradients, clipping and transparency in SVG images`

---

### Task 10: Text in SVG, and files from real programs

**Files:**
- Create: `src/Folikon.Core/Images/Svg/SvgText.cs`, `tests/assets/svg/{illustrator,inkscape,excel,drawio,scottplot,oxyplot-line,oxyplot-pie}.svg`
- Modify: `src/Folikon.Layout/Blocks/ImageBlock.cs`, `src/Folikon/Builders/ImageBuilder.cs`
- Test: `tests/Folikon.Conformance.Tests/{SvgTests,ApprovedPictureTests}.cs`, `tests/Folikon.Core.Tests/Images/Svg/SvgTextTests.cs`

**Interfaces:**
- Consumes: `TextPreparer` and the fonts of the document.
- Produces: `DrawingStep.Text(string Text, IReadOnlyList<double> X, IReadOnlyList<double> Y, double Size, bool Bold, bool Italic, TextAnchor Anchor, double Baseline, double? Length, bool IsSpacedEvenly, Paint? Fill, (Paint Paint, Pen Pen)? Stroke, Matrix Matrix)`. It is turned into glyphs when it is drawn, because only then the fonts are known; the form XObject is therefore stored once for each picture and font.

- [ ] **Step 1: Write the failing tests**
  - `Looks_like_the_reference` for `text` (`text tspan text-anchor font-size font-weight font-style dominant-baseline letter-spacing textLength`), as far as the files use Noto Sans.
  - `Letters_placed_for_another_font_are_spaced_evenly`: if a file names another font and gives a position for every letter, the text starts at the first position and ends where the last letter would end, with even spacing; with the same font, each position is exact.
  - `Spaces_and_line_breaks_in_the_file_do_not_matter`: ScottPlot's `"\n\t\t\t-0,5\n\t"` gives `-0,5`.
  - `Text_in_pictures_can_be_found_and_copied` with PdfPig. It belongs to the figure, whose description screen readers read instead.
  - `Missing_characters_follow_the_setting_of_the_document`: an error that names the image, or a replacement sign with `FOL001`.
  - **Review Focus 2:** `Files_from_real_programs_look_right`: approved pictures of all files above, looked at next to the original in a browser. No warnings except those expected in the test. The files for Illustrator, Inkscape, Excel and draw.io are written by hand after the structure that these programs export, because their own files cannot be made here; the README of the folder says so.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement.** All font families become the font of the document, except that `monospace` is not imitated. Weights from 600 are bold.
- [ ] **Step 4: Run, look at every picture, and see the tests pass.**
- [ ] **Step 5: Commit** `feat: draw text in SVG images`

---

### Task 11: Backgrounds and installed fonts

**Files:**
- Create: `src/Folikon.Core/Fonts/InstalledFonts.cs`
- Modify: `src/Folikon.Layout/Pages/DocumentLayout.cs`, `src/Folikon/{FontFamily,DocumentSettings}.cs`, `src/Folikon/Builders/{DocumentBuilder,SectionBuilder}.cs`
- Test: `tests/Folikon.Tests/{BackgroundTests,InstalledFontTests}.cs`, `tests/Folikon.Core.Tests/Fonts/InstalledFontTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  DocumentBuilder.Background(ImageSource? image), .FirstPageBackground(ImageSource? image);   SectionBuilder.Background(ImageSource? image);
  static FontFamily FontFamily.Installed(string name);                          // FontException if it is not installed; the message lists similar names
  internal static class InstalledFonts { static FontFiles? Find(string name, IReadOnlyList<string> folders);  static IReadOnlyList<string> SystemFolders { get; } }
  ```

- [ ] **Step 1: Write the failing tests**
  - `Backgrounds_fill_the_page_behind_everything`: as large as possible within the whole page, centred, drawn first, marked as decoration, stored once for 100 pages. `FirstPageBackground(null)` leaves the first page empty. A section can have its own or none.
  - `Finds_the_four_styles_of_a_family` in a folder with the built-in fonts and Source Sans, by the names in the fonts (name IDs 16 and 17, or 1 and 2), not by file name; capital and small letters do not matter; fonts in a `.ttc` file work.
  - `A_missing_style_is_reported_when_it_is_used`, as with `FromFiles`.
  - `Damaged_files_among_the_fonts_are_skipped`, and folders that cannot be read.
  - `Unknown_names_get_suggestions`: `"Notto Sans"` suggests `Noto Sans`.
  - `Works_with_the_fonts_of_this_computer`: skipped if there are none; loads the first family that allows embedding.
- [ ] **Step 2: Run and see them fail.**
- [ ] **Step 3: Implement.** Folders: Windows `%WINDIR%\Fonts` and `%LOCALAPPDATA%\Microsoft\Windows\Fonts`; Linux `/usr/share/fonts`, `/usr/local/share/fonts`, `~/.local/share/fonts`, `~/.fonts`; macOS `/System/Library/Fonts`, `/Library/Fonts`, `~/Library/Fonts`. Read only the name tables, once per process (an immutable list in a `Lazy`). The documentation says that such documents differ between computers.
- [ ] **Step 4: Run and see them pass.**
- [ ] **Step 5: Commit** `feat: add page backgrounds and installed fonts`

---

### Task 12: Samples 4 and 5, and the second preview

**Files:**
- Create: `tests/Samples/{ReportSample,LanguagesSample}.cs`, `tests/assets/svg/{chart-regions,chart-months,cover}.svg`
- Modify: `tests/Folikon.Conformance.Tests/{ConformanceTests,ApprovedPictureTests}.cs`, `tests/Folikon.Smoke/Program.cs`, `README.md`, `Directory.Build.props` (`0.1.0-preview.2`), `.github/workflows/ci.yml`

- [ ] **Step 1: Write the samples with the public API only.** Sample 4: about 60 pages with cover background, contents, three levels of headings, lists, links in both directions, 6 charts as SVG, tables over several pages, and two landscape sections. Sample 5: the same page of text in each of the 24 official EU languages, with contents, a list and the right language for each part.
- [ ] **Step 2: Write the failing tests:** both samples pass both standards; every number in the contents is right; every link and bookmark leads to its heading; approved pictures of the cover, the contents, a page with a chart, a landscape page, and three languages (German, Greek, Bulgarian).
- [ ] **Step 3: Run, fix what they find** (each with its own small test first), **and look at every page of both samples.**
- [ ] **Step 4: Measure** in Release: sample 4, and 1,000 pages of table with a table of contents in front. Expected: at most 2.2 times the time of the same document without contents, and at most 200 MB. Put the numbers into the carry-over notes for stage 5.
- [ ] **Step 5: Run `eng/check-package.ps1` and `eng/check-platforms.ps1`** with the two new samples. Expected: equal files on all 5 platforms.
- [ ] **Step 6: Open sample 4 in Adobe Acrobat**, if it is not already running and the owner is not busy: bookmarks are listed, no error is shown.
- [ ] **Step 7: Update the README:** the example at the top of this plan, compiled as a test; what SVG support covers; the list of gaps.
- [ ] **Step 8: Run everything** in both culture modes. Expected: all green.
- [ ] **Step 9: Commit** `feat: add report samples and prepare the second preview`

Publishing is not part of this plan.
