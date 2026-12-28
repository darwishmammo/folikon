# Text

```csharp
var document = Pdf.Create(doc =>
{
    doc.Title("House rules").Culture("en-GB");
    doc.Theme(new Theme { Accent = Color.FromHex("#0B6E4F"), TextSize = 11, ParagraphSpacing = 6.Pt });

    doc.Heading("House rules");
    doc.Paragraph(p => p.Text("Breakfast is from ").Text("7 to 10").Bold().Text(". ").Text("Later on request.").Italic());

    doc.Heading("Good to know", 2);
    doc.List(l =>
    {
        l.Item("Please leave the key at the reception.");
        l.Item(i =>
        {
            i.Paragraph("If something is missing:");
            i.NumberedList(n => n.Item("Call 9 from your room.").Item("Ask for the night porter."));
        });
    });

    doc.Paragraph(p => p.Text("More on ").Text("our website").Link("https://www.example.org/").Text(", or under ")
        .Text("Contact").LinkTo("contact").Text("."));
    doc.Paragraph("Bon séjour !").Language("fr").AlignCenter();
    doc.Heading("Contact", 2).Anchor("contact");
    doc.Paragraph("hello@example.org").Link("mailto:hello@example.org?subject=Question about my stay");
    doc.Paragraph("Prices include VAT.").Size(8).Color(Color.FromHex("#667085"));
});
document.Save("rules.pdf");
```

<img src="../../tests/Folikon.Conformance.Tests/Approved/guide-text.png" alt="House rules with a green title, a list with numbers inside it, links, and a centred sentence in French" width="560">

## Paragraphs and styles

- `Paragraph("…")` takes one style. Its methods change all of it: `Bold`, `Italic`, `Size`, `Color`, `AlignCenter`,
  `AlignRight`, `SpaceAfter`.
- `Paragraph(p => …)` mixes styles. Each method changes the `Text` before it.
- `\n` starts a new line in the same paragraph.
- `KeepWithNext` keeps a paragraph on the page of what follows. Headings always do that, and at least two lines of a
  paragraph are on each side of a page break.
- `NoWrap` keeps a text on one line. If there is no room for it, saving stops with an error. Amounts, dates and
  percentages are never divided anyway.
- A soft hyphen (`\u00AD`) shows where a long word may be divided. Folikon does not find such places by itself.

## Headings

Use level 1 for the title of the document and for chapters, and 2 to 6 below them. A level cannot be skipped on the way
down: people who use a screen reader find their way by the headings, and would miss one. Headings also become bookmarks
and [contents](pages.md#contents-and-bookmarks).

## Theme

A theme holds what is the same everywhere: `Font`, `TextSize`, `LineHeight`, the distances, and the colours of text,
headings (`Accent`), links, lines and table headers. All sizes follow `TextSize`: a heading of level 1 is twice as large.

## Languages

`Culture` sets the language of the document. `Language("fr")` marks a part in another one, so that a screen reader speaks it
with the right voice and fonts use the right letters: a Bulgarian д looks different from a Russian one.

Numbers, money and dates are written as usual in 39 cultures of Europe and America, for example `de-DE`, `de-AT`, `fr-FR` and
`en-US`. An error lists them if you name another one. They are part of Folikon and do not change with the computer.

Folikon writes Latin, Greek and Cyrillic, which covers all official languages of the EU. Arabic, Hebrew, Chinese and other
scripts are not supported yet and give an error that names the character.

## Lists

`List` has bullets, `NumberedList` has numbers. Lists inside others change their signs: • – · and 1. a) i. You can
choose with `Style`, begin later with `StartAt`, and set the distance with `ItemSpacing`. An item can contain anything,
also tables and images.

## Links

`Link` leads to a website (`https:`, `http:`), an e-mail address (`mailto:`) or a telephone number (`tel:`). Other addresses are
refused, because they could start programs. `LinkTo` leads to a place that `Anchor` has named, before or after it. A
link to a name that does not exist stops with an error before anything is written.

If the text of a link does not say where it leads, such as "more", add a description:
`.Link("https://www.example.org/", "More about our rooms")`. In headers and footers, links stay plain text.
