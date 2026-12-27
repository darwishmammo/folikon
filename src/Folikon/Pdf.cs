namespace Folikon;

/// <summary>Creates PDF documents that conform to PDF/A-3a (archiving) and PDF/UA-1 (accessibility).</summary>
public static class Pdf
{
    /// <summary>Describes a document. Nothing is laid out or written before it is saved.</summary>
    /// <param name="build">Sets the title and culture, and adds the content.</param>
    /// <example>
    /// <code>
    /// Pdf.Create(doc =>
    /// {
    ///     doc.Title("Hello");
    ///     doc.Culture("en-GB");
    ///     doc.Heading("Hello");
    ///     doc.Paragraph("This is a PDF.");
    /// }).Save("hello.pdf");
    /// </code>
    /// </example>
    public static PdfDocument Create(Action<DocumentBuilder> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        var builder = new DocumentBuilder();
        build(builder);
        // The only place where Folikon looks at the clock. Documents with a fixed date are the same every time.
        builder.Settings.Created ??= DateTimeOffset.UtcNow;
        return new PdfDocument(builder);
    }
}
