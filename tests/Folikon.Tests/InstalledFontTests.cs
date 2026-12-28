using Folikon.Core.Tests;

namespace Folikon.Tests;

public class InstalledFontTests
{
    [Fact]
    public void Unknown_names_give_an_error_that_helps()
    {
        var message = Assert.Throws<FontException>(() => FontFamily.Installed("Nott Existing Font 4711")).Message;
        Assert.All(["'Nott Existing Font 4711'", "FromFiles"], t => Assert.Contains(t, message));
        Assert.Equal("name", Assert.Throws<ArgumentNullException>(() => FontFamily.Installed(null!)).ParamName);
    }

    /// <summary>Which fonts there are depends on the computer, but nearly all with a screen have one of these.</summary>
    [Fact]
    public void Works_with_the_fonts_of_this_computer()
    {
        foreach (var name in new[] { "segoe ui", "Arial", "DejaVu Sans", "Liberation Sans", "Helvetica Neue" })
        {
            FontFamily family;
            try { family = FontFamily.Installed(name); }
            catch (FontException) { continue; }
            Assert.Equal(name, family.Name, ignoreCase: true);
            using var pdf = new PdfInspector(Pdf.Create(doc =>
            {
                doc.Title("Fonts").Culture("en-GB").Theme(new Theme { Font = family });
                doc.Heading("Bold");
                doc.Paragraph("Usual");
            }).ToArray());
            var fonts = pdf.Pdf.GetPage(1).Letters.Select(l => l.FontName).Distinct().ToList();
            Assert.Equal(2, fonts.Count);
            Assert.Contains("Bold", fonts[0]);
            return;
        }
        Assert.Skip("None of the usual fonts are on this computer.");
    }
}
