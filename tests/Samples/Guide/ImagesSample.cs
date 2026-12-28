namespace Folikon.Samples.Guide;

internal static class ImagesSample
{
    // A chart library would write this. It is short so that everybody can see what is in it.
    private const string Chart = """
        <svg viewBox="0 0 320 120" xmlns="http://www.w3.org/2000/svg" font-size="11">
          <g fill="#1F4E79"><rect x="60" y="12" width="164" height="22"/><rect x="60" y="48" width="236" height="22"/><rect x="60" y="84" width="118" height="22"/></g>
          <g text-anchor="end"><text x="52" y="27">North</text><text x="52" y="63">South</text><text x="52" y="99">West</text></g>
          <g><text x="230" y="27">41</text><text x="302" y="63">59</text><text x="184" y="99">29</text></g>
        </svg>
        """;

    public static PdfDocument Create(string folder)
    {
        File.WriteAllText(Path.Combine(folder, "customers.svg"), Chart);
        var document = Pdf.Create(doc =>
        {
            doc.Title("Customers").Culture("en-GB");
            doc.Heading("New customers by region");
            doc.Image(Path.Combine(folder, "customers.svg"), alt: "Bar chart of new customers: South 59, North 41, West 29").Width(110.Mm);
            doc.Paragraph("The south leads again.");
        });
        document.Save(Path.Combine(folder, "customers.pdf"));
        return document;
    }

    public static void Reuse(byte[] logoBytes)
    {
        var logo = ImageSource.FromBytes(logoBytes, "logo.png");    // read and checked once

        PdfDocument Letter(string name) => Pdf.Create(doc =>
        {
            doc.Title($"Letter to {name}").Culture("en-GB");
            doc.Header(h => h.DecorativeImage(logo).Height(12.Mm).AlignRight());
            doc.Paragraph($"Dear {name},");
        });
        Letter("Ms Jones").ToArray();
    }
}
