# Security

## Report a problem

Please do not open a public issue. Use **Security → Report a vulnerability** on GitHub, which only the maintainers can see. Send
the smallest file or code that shows the problem. You get an answer within a week.

## What counts

Folikon is made for servers that process files and texts from strangers. So these are security problems, also if no data
leaks:

- An image (SVG, PNG, JPEG), a font, or an invoice in XML makes the program crash or run without an end, or needs far more memory than
  [the guide says](docs/guide/servers.md#files-from-strangers).
- Such a file makes Folikon open another file or a website.
- An exception that is neither a `FolikonException` nor described in the documentation, if somebody else can cause it with a
  file or a text.
- A text from a user becomes something else in the PDF, such as a link, a script or another object.
- A link leads to an address that Folikon promises to refuse, such as `javascript:`.

## Versions

The latest version gets corrections. After version 2 has appeared, 1.x gets them for at least another year.
