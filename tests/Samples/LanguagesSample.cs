using Folikon;
using Folikon.Tests.Shared;

namespace Folikon.Samples;

/// <summary>A page in each of the 24 official languages of the European Union, written with the public API only.</summary>
internal static class LanguagesSample
{
    /// <summary>The name of each language in itself, a country where it is spoken, and the motto of the European Union.</summary>
    public static IReadOnlyList<(string Culture, string Name, string Motto)> Languages { get; } =
    [
        ("bg-BG", "Български", "Единство в многообразието"), ("cs-CZ", "Čeština", "Jednotná v rozmanitosti"), ("da-DK", "Dansk", "Forenet i mangfoldighed"), ("de-DE", "Deutsch", "In Vielfalt geeint"),
        ("el-GR", "Ελληνικά", "Ενωμένη στην πολυμορφία"), ("en-IE", "English", "United in diversity"), ("es-ES", "Español", "Unida en la diversidad"), ("et-EE", "Eesti", "Ühinenud mitmekesisuses"),
        ("fi-FI", "Suomi", "Moninaisuudessaan yhtenäinen"), ("fr-FR", "Français", "Unie dans la diversité"), ("ga-IE", "Gaeilge", "Aontaithe san éagsúlacht"), ("hr-HR", "Hrvatski", "Ujedinjeni u raznolikosti"),
        ("hu-HU", "Magyar", "Egység a sokféleségben"), ("it-IT", "Italiano", "Unita nella diversità"), ("lt-LT", "Lietuvių", "Suvienijusi įvairovę"), ("lv-LV", "Latviešu", "Vienota daudzveidībā"),
        ("mt-MT", "Malti", "Magħquda fid-diversità"), ("nl-NL", "Nederlands", "In verscheidenheid verenigd"), ("pl-PL", "Polski", "Zjednoczona w różnorodności"), ("pt-PT", "Português", "Unida na diversidade"),
        ("ro-RO", "Română", "Unită în diversitate"), ("sk-SK", "Slovenčina", "Zjednotení v rozmanitosti"), ("sl-SI", "Slovenščina", "Združena v raznolikosti"), ("sv-SE", "Svenska", "Förenade i mångfalden"),
    ];

    public static PdfDocument Create() => Pdf.Create(doc =>
    {
        doc.Title("Languages of the European Union").Culture("en-IE").Created(new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero));
        doc.Footer(f => f.PageNumbers("{0} / {1}").AlignCenter());
        doc.Heading("Languages of the European Union").Anchor("start");
        doc.Paragraph("The European Union has 24 official languages. Each page shows the motto of the Union, a sentence from an invoice, the letters that the language needs, and how dates, numbers and amounts are written.");
        doc.TableOfContents(levels: 2).Dots(false);
        foreach (var (culture, name, motto) in Languages)
        {
            var (format, code) = (Formats.For(culture), culture[..2]);
            doc.PageBreak();
            doc.Heading(name, 2).Language(code);
            doc.Paragraph(motto).Size(16).Italic().Language(code);
            doc.Paragraph(EuText.Sentences[code]).Size(12).Language(code);
            doc.Paragraph(string.Join(' ', EuText.Letters[code].EnumerateRunes())).Size(12).Language(code);
            doc.List(l =>
            {
                foreach (var text in new[] { format.LongDate(new(2026, 12, 28)), format.Date(new(2026, 12, 28)), format.Number(1234567.89m, 2), format.Money(-1234.5m, "EUR"), format.Percent(0.195m, 1) })
                    l.Item(i => i.Paragraph(text).Language(code));
            });
            doc.Paragraph("Back to the beginning").LinkTo("start").Size(8.5);
        }
    });
}
