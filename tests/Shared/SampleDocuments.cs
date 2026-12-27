using Folikon.Core.Documents;
using Folikon.Core.Fonts;
using Folikon.Core.Text;

namespace Folikon.Tests.Shared;

/// <summary>Documents that every check runs on: validators, rendering, text extraction and platform comparison.</summary>
internal static class SampleDocuments
{
    public const double PageWidth = 595.28, PageHeight = 841.89, Margin = 56.69;
    public const double HeadingSize = 20, HeadingBaseline = 100;
    public const string Heading = "Rechnung 2026-001";

    private static readonly RgbColor Black = new(0, 0, 0), Gray = new(110, 110, 110);

    public static IReadOnlyDictionary<string, Action<Stream>> All { get; } = new SortedDictionary<string, Action<Stream>>(StringComparer.Ordinal)
    {
        ["cff-font"] = WriteCffFont,
        ["eu-languages"] = WriteEuLanguages,
        ["one-page"] = WriteOnePage,
    };

    public static void WriteOnePage(Stream stream) => WritePage(stream, DefaultFonts.Bold, DefaultFonts.Regular);

    public static void WriteCffFont(Stream stream)
    {
        var font = LoadSourceSans();
        WritePage(stream, font, font);
    }

    public static void WriteEuLanguages(Stream stream)
    {
        var document = new DocumentWriter(stream, Properties("EU languages", "en"));
        var page = document.BeginPage(PageWidth, PageHeight);
        Draw(page, document.Root.AddChild(StructureType.Heading1), HeadingBaseline, HeadingSize, DefaultFonts.Bold, "Languages of the European Union", "en");
        var y = 140.0;
        FontFace[] faces = [DefaultFonts.Regular, DefaultFonts.Italic, DefaultFonts.Bold, DefaultFonts.BoldItalic];
        foreach (var (i, (language, text)) in EuText.Sentences.Index())
        {
            Draw(page, document.Root.AddChild(StructureType.Paragraph), y, 11, faces[i % faces.Length], text, language);
            y += 22;
        }
        document.Finish();
    }

    /// <summary>Everything the sample shows, in drawing order.</summary>
    public static IEnumerable<string> TextOf(string sample) => sample == "eu-languages"
        ? EuText.Sentences.Values.Prepend("Languages of the European Union")
        : OnePageLines.Select(l => l.Text).Append("Seite 1 von 1");

    public static DocumentProperties Properties(string title, string language) =>
        new() { Title = title, Language = language, Created = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero) };

    public static FontFace LoadSourceSans() =>
        FontFace.Load(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fonts", "SourceSans3-Regular.otf")));

    public static IReadOnlyList<ShapedRun> Shape(FontFace font, string text, string language) =>
        new TextPreparer(new OpenTypeShaper(), new(font), MissingCharacterPolicy.Fail, _ => { }).Prepare(text, language);

    public static double WidthOf(ShapedRun run, double size) => run.Glyphs.Sum(g => g.AdvanceX) * size / run.Font.UnitsPerEm;

    // Lines end with a space so that screen readers do not join the last word with the next line.
    private static readonly (int Paragraph, string Text)[] OnePageLines =
    [
        (0, Heading),
        (1, "Sehr geehrte Frau Müller, vielen Dank für Ihren Auftrag über "),
        (1, "1.234,50\u00A0€. Affenbrotbaum, Auflage und Schifffahrt prüfen die Ligaturen."),
        (2, "Bitte überweisen Sie den Betrag bis zum 31.\u00A0Januar 2027. AV Ta m\u0303 e\u0301"),
    ];

    private static void WritePage(Stream stream, FontFace headingFont, FontFace textFont)
    {
        var document = new DocumentWriter(stream, Properties(Heading, "de-DE"));
        var page = document.BeginPage(PageWidth, PageHeight);
        page.FillDecoration(Margin, 112, PageWidth - 2 * Margin, 0.75, Gray);
        StructureElement? element = null;
        var (paragraph, y) = (-1, 0.0);
        foreach (var line in OnePageLines)
        {
            if (line.Paragraph != paragraph)
            {
                element = document.Root.AddChild(line.Paragraph == 0 ? StructureType.Heading1 : StructureType.Paragraph);
                y = line.Paragraph == 0 ? HeadingBaseline : y + (line.Paragraph == 1 ? 45 : 26);
            }
            else y += 16;
            paragraph = line.Paragraph;
            var (font, size) = line.Paragraph == 0 ? (headingFont, HeadingSize) : (textFont, 11);
            Draw(page, element!, y, size, font, line.Text, "de");
        }
        foreach (var run in Shape(textFont, "Seite 1 von 1", "de")) page.DrawDecorationText(Margin, 800, 9, Gray, run);
        document.Finish();
    }

    private static void Draw(PageCanvas page, StructureElement element, double y, double size, FontFace font, string text, string language)
    {
        var x = Margin;
        foreach (var run in Shape(font, text, language))
        {
            page.DrawText(element, x, y, size, Black, run);
            x += WidthOf(run, size);
        }
    }
}
