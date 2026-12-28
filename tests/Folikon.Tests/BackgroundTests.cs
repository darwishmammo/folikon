using System.Text;
using Folikon.Core.Tests;
using UglyToad.PdfPig.Tokens;

namespace Folikon.Tests;

public class BackgroundTests
{
    private static readonly ImageSource Square = Svg("<rect width='100' height='100' fill='#E9F1F7'/>"), Other = Svg("<circle cx='50' cy='50' r='50' fill='#F4A261'/>");

    [Fact]
    public void Backgrounds_fill_the_page_behind_everything()
    {
        using var pdf = Create(doc =>
        {
            doc.Background(Square).Header(h => h.Paragraph("Header"));
            for (var i = 0; i < 100; i++) { doc.Paragraph($"{i}"); doc.PageBreak(); }
        });
        Assert.Equal(100, pdf.Pdf.NumberOfPages);
        var forms = new HashSet<object>();
        for (var i = 0; i < 100; i++)
        {
            forms.Add(((IndirectReferenceToken)((DictionaryToken)pdf.Get(pdf.Catalog, $"Pages/Kids/{i}/Resources/XObject")).Data.Single().Value).Data);
            var content = PdfInspector.Text(pdf.Get<StreamToken>(pdf.Catalog, $"Pages/Kids/{i}/Contents"));
            // As large as possible on A4, in the middle, before anything else, and skipped by screen readers.
            Assert.StartsWith("/Artifact BMC\nq\n595.28 0 0 595.28 0 123.305 cm", content.Replace("/Artifact  BMC", "/Artifact BMC"));
        }
        Assert.Single(forms);
        Assert.DoesNotContain(Tag.Read(pdf).All, t => t.Type == "Figure");
    }

    [Fact]
    public void The_first_page_and_sections_can_have_others()
    {
        static void Pages(DocumentBuilder doc)
        {
            doc.Paragraph("1");
            doc.PageBreak();
            doc.Paragraph("2");
            doc.Section(s => s.Page(PageSize.A5.Landscape()).Paragraph("3"));
            doc.Section(s => s.Background(null).Paragraph("4"));
            doc.Section(s => s.Background(Other).Paragraph("5"));
        }
        Assert.Equal("Fm1 Fm1 Fm1 - Fm2", Names(doc => { doc.Background(Square); Pages(doc); }));
        Assert.Equal("- Fm1 Fm1 - Fm2", Names(doc => { doc.Background(Square).FirstPageBackground(null); Pages(doc); }));
        Assert.Equal("Fm1 - - - Fm1", Names(doc => { doc.FirstPageBackground(Other); Pages(doc); }));
        Assert.Equal("- - - - Fm1", Names(doc => { doc.Background(Square).Background(null); Pages(doc); }));

        static string Names(Action<DocumentBuilder> build)
        {
            using var pdf = Create(build);
            return string.Join(" ", Enumerable.Range(0, pdf.Pdf.NumberOfPages).Select(i =>
                ((DictionaryToken)pdf.Get(pdf.Catalog, $"Pages/Kids/{i}/Resources")).Data.TryGetValue("XObject", out var pictures) ? ((DictionaryToken)pdf.Resolve(pictures)).Data.Single().Key : "-"));
        }
    }

    [Fact]
    public void Problems_are_reported_like_those_of_other_images()
    {
        var document = Pdf.Create(doc => { Start(doc).Background(Svg("<rect filter='url(#a)' width='9' height='9'/>")); doc.Paragraph("a"); });
        document.ToArray();
        Assert.Equal("FOL010", Assert.Single(document.Warnings).Code);

        var stream = new MemoryStream();
        var message = Assert.Throws<MissingCharacterException>(() => Pdf.Create(doc => { Start(doc).FirstPageBackground(Svg("<text>✓</text>", "cover.svg")); doc.Paragraph("a"); }).Save(stream)).Message;
        Assert.Contains("'cover.svg'", message);
        Assert.Equal(0, stream.Length);
    }

    private static ImageSource Svg(string content, string name = "a.svg") => ImageSource.FromBytes(Encoding.UTF8.GetBytes($"<svg viewBox='0 0 100 100' xmlns='http://www.w3.org/2000/svg'>{content}</svg>"), name);

    private static DocumentBuilder Start(DocumentBuilder doc) => doc.Title("Backgrounds").Culture("en-GB").Created(new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero));

    private static PdfInspector Create(Action<DocumentBuilder> build) => new(Pdf.Create(doc => build(Start(doc))).ToArray());
}
