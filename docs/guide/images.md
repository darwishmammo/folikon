# Images

```csharp
doc.Heading("New customers by region");
doc.Image("customers.svg", alt: "Bar chart of new customers: South 59, North 41, West 29").Width(110.Mm);
doc.Paragraph("The south leads again.");
```

<img src="../../tests/Folikon.Conformance.Tests/Approved/guide-images.png" alt="A page with a bar chart of new customers in three regions" width="560">

## Descriptions

`alt` says what an image shows, for people who cannot see it. Say what matters: not "a chart", but what the chart tells.
An image that adds nothing, such as a logo in a header, is added with `DecorativeImage`. Screen readers skip it.

## Size

Without a size, an image is as large as its pixels at 96 dpi, or as wide as its place if it is larger. `Width` or `Height`
sets one side, and the other follows. For print, photos should have about 300 pixels for each inch.

## Using an image several times

```csharp
var logo = ImageSource.FromBytes(logoBytes, "logo.png");    // read and checked once
```

An `ImageSource` can be used in any number of documents and by several threads. Read a logo once when your program starts.
In a file, the same image is only stored once.

## Formats

- **PNG**, also with transparency and colour profiles, up to 50 million pixels.
- **JPEG**, which is stored as it is, without any loss. Photos that are stored turned are shown upright.
- **SVG**, also compressed (`.svgz`).

Convert other formats, such as WebP or GIF, to PNG first. The error names the format.

## SVG and charts

SVG stays sharp at any size and needs little room. Folikon draws what chart libraries and drawing programs write: shapes, style
sheets, gradients, clipping, transparency, images and text. ScottPlot, for example, gives you the file with
`plot.GetSvgXml(600, 400)`, and OxyPlot with its `SvgExporter`.

- **Text has the font of the document,** not the one that the file names. Charts then match the text around them, and look
  the same on every computer.
- **What Folikon cannot draw is left out, with a warning** ([FOL010](../messages.md#fol010)): filters, masks, patterns, arrowheads,
  repeating gradients, text on a path, and HTML inside the picture. Look at `document.Warnings` when you try a new kind of
  file. If something is missing, save the picture as PNG with twice the size.
- **Colours** can be names, `#1F4E79`, `rgb()` and `hsl()`. Newer ones such as `oklch()`, and names that a website defines
  (`var(--accent)`), are not understood and give a warning.
- Folikon never opens other files or websites that an SVG file refers to.
