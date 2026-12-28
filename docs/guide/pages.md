# Pages

```csharp
doc.Title("Annual report 2026").Culture("en-GB");
doc.Page(PageSize.A4).Margins(22.Mm);
doc.FirstPageHeader(h => h.Paragraph("Example Ltd").Bold());
doc.Header(h => h.Paragraph("Annual report 2026").AlignRight());
doc.Footer(f => { f.Line(); f.PageNumbers("Page {0} of {1}").AlignCenter(); });

doc.Heading("Annual report 2026");
doc.TableOfContents();
doc.PageBreak();
```

<img src="../../tests/Folikon.Conformance.Tests/Approved/guide-pages.png" alt="The first page of a report with a table of contents, and a footer with a line and the page number" width="420">

## Sizes and margins

A4 upright with margins of 20 millimetres is the default. `PageSize` also has A3, A5 and Letter, `Landscape()` turns them, and
`new PageSize(210.Mm, 99.Mm)` makes any other. Lengths are written as `12.Mm`, `2.Cm`, `1.Inch` or `10.Pt`; a plain
number means points (1/72 inch).

## Headers and footers

They can contain everything except tables of contents and page breaks, and take the room that they need.
`FirstPageHeader` replaces the header on the first page, for example by a letterhead. `PageNumbers` can also stand in
the document itself.

Screen readers skip headers and footers, as the standard demands, because nobody wants to hear them on every page. So whatever
matters, such as a telephone number, must be in the document as well.

## Columns, boxes and lines

```csharp
doc.Row(r =>
{
    r.Share(2, c => c.Paragraph("The north has grown every month. The south has lost customers to a new competitor."));
    r.Item(c => c.Box(b => b.Paragraph("Best month: December")).Padding(6.Pt).Border());
});
```

`Item` shares the width equally, `Share` by weight, `Item(40.Mm, …)` is fixed, and `Fit` is as wide as its content. Screen
readers read one column after the other. `Box` adds padding, a background and a border; `Line` and `Space` do what they say.

## Page breaks

Folikon breaks pages by itself and avoids what looks bad: a heading alone at the bottom, one line of a paragraph on its own,
a divided row. `KeepTogether` keeps more things on one page:

```csharp
doc.KeepTogether(k =>
{
    k.Heading("Next steps", 2);
    k.List(l => l.Item("Open a second shop in the north.").Item("Visit all customers in the south."));
});
```

`PageBreak` begins a new page. While you work on a layout, `doc.ShowOutlines()` draws a thin line around each block.

## Sections with other pages

```csharp
doc.Section(s =>
{
    s.Page(PageSize.A4.Landscape());
    s.Heading("Figures");
    s.Table(months, t =>
    {
        t.Column("Month", x => x.Name);
        t.Column("North", x => x.North).AsMoney("GBP");
        t.Column("South", x => x.South).AsMoney("GBP");
        t.Column("West", x => x.West).AsMoney("GBP");
    });
});
```

A section begins on a new page, and so does what follows it. Size, margins, header, footer and background that it does not set
stay as they are. Page numbers continue.

## Contents and bookmarks

`TableOfContents` lists the headings that follow, with their pages and links to them. At the end of a document, it lists those
before it instead, as in many French books. `levels: 2` leaves out deeper headings. The numbers are always right, also if
the contents need several pages.

Every document with headings has bookmarks, which readers show next to the pages. The panel opens by itself if
there is a table of contents. `NoBookmarks` leaves them out.

## Backgrounds

`Background(image)` puts a picture behind everything on each page, and `FirstPageBackground` only on the first one, for a
cover or a letterhead. An SVG image is sharp at any size. Screen readers skip it, so repeat important texts in the document.
PDF letterheads are not supported yet; most programs can save them as SVG.
