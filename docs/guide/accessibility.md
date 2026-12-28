# Accessibility and archiving

Every document that Folikon creates conforms to two standards. There is no setting for it, and nothing to switch on.

| Standard | What it means |
|---|---|
| **PDF/A-3a** (ISO 19005-3) | The file contains everything that it needs, such as fonts and colours, and looks the same in decades. Archives ask for it, and electronic invoices are based on it. |
| **PDF/UA-1** (ISO 14289-1) | Software can read the file aloud in the right order, with headings, tables, lists, links and descriptions of images. Since June 2025, the European Accessibility Act demands that many services for consumers are accessible. |

## What Folikon does for you

- Everything has a meaning in the file: heading, paragraph, list, table with its headers, link, figure or decoration.
- The order of reading is the order in which you add things.
- Page numbers, lines, backgrounds and repeated table headers are marked as decoration, so nobody has to listen to them.
- The language is stored, also for parts in another one.
- Text can be searched and copied, also with ligatures and accents.
- What would break a standard is an error, with the way to fix it: no title, no language, an image without a description, a heading
  that skips a level, a table without a header.

## What only you can do

A program cannot judge whether something makes sense. Check these before you send a new kind of document:

1. **Descriptions of images.** Would somebody who only hears it know what the image tells?
2. **Order.** Columns are read one after the other. Does the text still make sense?
3. **Headings.** Do they name what follows? People jump from one to the next.
4. **Headers and footers.** Screen readers skip them. Is anything only there, such as a telephone number or a tax number? Put it into
   the document as well.
5. **Colour.** Is anything only shown by a colour, such as red for overdue? Say it in words as well.
6. **Contrast.** Is the text dark enough? For normal text, the ratio should be at least 4.5 to 1.
7. **Links.** Is every e-mail address and website in the text a link? It saves people from typing it.
8. **Your own layout.** With `Heading`, `List` and `Table` you get the right meaning. A row of paragraphs that looks like a
   table is not one.

## How to check a document

- [veraPDF](https://verapdf.org) checks both standards. The tests of Folikon run it on every kind of document.
- [PAC](https://pac.pdf-accessibility.org) checks PDF/UA and shows what a screen reader gets. It is free, for Windows. The samples of
  Folikon [fulfil](../checks-1.0.md) all that it checks.
- A screen reader such as [NVDA](https://www.nvaccess.org), which is free as well, gives the real impression.

Adobe Acrobat shows a blue bar with "This file claims compliance with the PDF/A standard". This is a good sign and not an
error.
