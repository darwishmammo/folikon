namespace Folikon.Samples.Guide;

internal static class FontsSample
{
    public static PdfDocument Create(string folder)
    {
        File.Copy(Path.Combine(AppContext.BaseDirectory, "fonts", "SourceSans3-Regular.otf"), Path.Combine(folder, "SourceSans3-Regular.otf"), overwrite: true);
        var font = FontFamily.FromFiles(Path.Combine(folder, "SourceSans3-Regular.otf"));

        var document = Pdf.Create(doc =>
        {
            doc.Title("Fonts").Culture("en-GB");
            doc.Theme(new Theme { Fallbacks = [font] });
            doc.Paragraph("Fonts of your own are embedded, so every reader sees the same.");
        });
        document.Save(Path.Combine(folder, "fonts.pdf"));
        return document;
    }

    // Needs the four files of a family, which are not part of the tests.
    public static Theme Family()
    {
        var corporate = FontFamily.FromFiles("Corporate-Regular.ttf", bold: "Corporate-Bold.ttf", italic: "Corporate-Italic.ttf", boldItalic: "Corporate-BoldItalic.ttf");
        return new Theme { Font = corporate };
    }

    public static Theme Installed()
    {
        return new Theme { Font = FontFamily.Installed("Segoe UI") };
    }
}
