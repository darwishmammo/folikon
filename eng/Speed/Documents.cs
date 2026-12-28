using System.Globalization;
using MigraDoc.DocumentObjectModel;
using MigraDoc.Rendering;
using PdfSharp.Fonts;

namespace Folikon.Speed;

/// <summary>The content that both libraries show: an address, a heading, a table, and page numbers with their total.</summary>
internal static class Content
{
    public const string Address = "Schreinerei Groß & Söhne\nLindenallee 8\n10115 Berlin", Title = "Rechnung 2026-117", End = "Zahlbar innerhalb von 30 Tagen ohne Abzug.",
        Intro = "Vielen Dank für Ihren Auftrag. Wir berechnen Ihnen die folgenden Leistungen:";

    public static readonly string[] Headers = ["Nr.", "Text", "Zahl", "Preis", "Datum"];

    public sealed record Line(int Number, string Text, decimal Quantity, decimal Price, DateOnly Date);

    public static IEnumerable<Line> Lines(int count) => Enumerable.Range(0, count).Select(i => new Line(i + 1, $"Position {i} mit etwas Text", i * 1.25m, i * 3.1m, new DateOnly(2026, 1, 1).AddDays(i % 365)));
}

/// <summary>With tags and everything else that PDF/A-3a and PDF/UA-1 ask for, because Folikon always writes them.</summary>
internal static class FolikonDocument
{
    public static byte[] Create(int rows) => Pdf.Create(doc =>
    {
        doc.Title(Content.Title).Culture("de-DE").Created(new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero)).Footer(f => f.PageNumbers("Seite {0} von {1}"));
        doc.Paragraph(Content.Address);
        doc.Heading(Content.Title);
        doc.Paragraph(Content.Intro);
        doc.Table(Content.Lines(rows), t =>
        {
            t.Column(Content.Headers[0], x => x.Number);
            t.Column(Content.Headers[1], x => x.Text);
            t.Column(Content.Headers[2], x => x.Quantity).AsNumber(2);
            t.Column(Content.Headers[3], x => x.Price).AsMoney("EUR");
            t.Column(Content.Headers[4], x => x.Date);
        });
        doc.Paragraph(Content.End);
    }).ToArray();
}

/// <summary>A plain PDF without tags.</summary>
internal static class MigraDocDocument
{
    private const double Margin = 56;

    static MigraDocDocument() => GlobalFontSettings.FontResolver = new Fonts();

    public static byte[] Create(int rows)
    {
        var german = CultureInfo.GetCultureInfo("de-DE");
        var document = new Document { Info = { Title = Content.Title } };
        var normal = document.Styles["Normal"]!;
        (normal.Font.Name, normal.Font.Size) = ("Noto Sans", 10);
        var section = document.AddSection();
        section.PageSetup = document.DefaultPageSetup.Clone();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.LeftMargin = section.PageSetup.RightMargin = Margin;
        section.AddParagraph(Content.Address);
        var title = section.AddParagraph(Content.Title);
        (title.Format.Font.Size, title.Format.Font.Bold) = (16, true);
        section.AddParagraph(Content.Intro);

        var table = section.AddTable();
        foreach (var width in new double[] { 40, 213, 75, 85, 70 }) table.AddColumn(Unit.FromPoint(width));
        for (var i = 2; i < Content.Headers.Length; i++) table.Columns[i].Format.Alignment = ParagraphAlignment.Right;
        var header = table.AddRow();
        (header.HeadingFormat, header.Format.Font.Bold, header.Borders.Bottom.Width) = (true, true, 1);
        for (var i = 0; i < Content.Headers.Length; i++) header.Cells[i].AddParagraph(Content.Headers[i]);
        foreach (var line in Content.Lines(rows))
        {
            var row = table.AddRow();
            (row.TopPadding, row.BottomPadding, row.Borders.Bottom.Width) = (3, 3, 0.5);
            string[] texts = [line.Number.ToString(german), line.Text, line.Quantity.ToString("N2", german), line.Price.ToString("N2", german) + " €", line.Date.ToString("d", german)];
            for (var i = 0; i < texts.Length; i++) row.Cells[i].AddParagraph(texts[i]);
        }
        section.AddParagraph(Content.End);
        var footer = section.Footers.Primary.AddParagraph();
        footer.AddText("Seite ");
        footer.AddPageField();
        footer.AddText(" von ");
        footer.AddNumPagesField();

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        var pdf = new MemoryStream();
        renderer.PdfDocument.Save(pdf);
        return pdf.ToArray();
    }

    /// <summary>The same fonts that are built into Folikon.</summary>
    private sealed class Fonts : IFontResolver
    {
        public byte[] GetFont(string faceName) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fonts", faceName));

        public FontResolverInfo ResolveTypeface(string familyName, bool isBold, bool isItalic) => new($"NotoSans-{(isBold ? isItalic ? "BoldItalic" : "Bold" : isItalic ? "Italic" : "Regular")}.ttf");
    }
}
