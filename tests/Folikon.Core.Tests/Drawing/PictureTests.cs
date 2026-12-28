using Folikon.Core.Documents;
using Folikon.Core.Drawing;
using Folikon.Tests.Shared;
using UglyToad.PdfPig.Tokens;
using static Folikon.Core.Tests.Images.Svg.SvgTest;

namespace Folikon.Core.Tests.Drawing;

public class PictureTests
{
    [Fact]
    public void The_same_picture_is_stored_once()
    {
        const string content = "<rect width='50' height='100'/>";
        using var pdf = Write(document =>
        {
            for (var i = 0; i < 3; i++)
            {
                var page = document.BeginPage(200, 200);
                // Loaded twice, but the files are equal.
                page.DrawImage(null, Picture(content), 0, 0, 100, 100);
                page.DrawImage(null, Picture(content), 100, 100, 50, 50);
            }
            document.BeginPage(200, 200).DrawImage(null, Picture(content + " "), 0, 0, 100, 100);
        });
        var forms = Enumerable.Range(0, 4).Select(i => ((IndirectReferenceToken)((DictionaryToken)pdf.Get(pdf.Catalog, $"Pages/Kids/{i}/Resources/XObject")).Data.Single().Value).Data).ToList();
        Assert.Equal(2, forms.Distinct().Count());
        Assert.Equal(forms[0], forms[2]);
    }

    /// <summary>No validator notices if these are missing, but some readers do.</summary>
    [Fact]
    public void A_picture_describes_itself_completely()
    {
        using var pdf = Write(document =>
        {
            var figure = document.Root.AddChild(StructureType.Figure);
            figure.Description = "A square";
            document.BeginPage(200, 200).DrawImage(figure, Picture("<rect width='50' height='100' fill='red'/>"), 20, 30, 40, 40);
        });
        var form = pdf.Get<StreamToken>(pdf.Catalog, "Pages/Kids/0/Resources/XObject/Fm1");
        Assert.Equal(("XObject", "Form"), (pdf.Name(form, "Type"), pdf.Name(form, "Subtype")));
        Assert.Equal([0, 0, 100, 100], Numbers(form, "BBox"));
        Assert.Equal([0.01, 0, 0, -0.01, 0, 1], Numbers(form, "Matrix"));
        Assert.True(form.StreamDictionary.Data.ContainsKey("Resources"));
        Assert.False(((DictionaryToken)pdf.Get(pdf.Catalog, "Pages/Kids/0")).Data.ContainsKey("Group"));
        Assert.Contains("40 0 0 40 20 130 cm", PdfInspector.Text(pdf.Get<StreamToken>(pdf.Catalog, "Pages/Kids/0/Contents")));
        // Where the picture is, for programs that read the structure.
        Assert.Equal([20, 130, 60, 170], pdf.Get<ArrayToken>(pdf.Catalog, "StructTreeRoot/K/K/0/A/BBox").Data.Select(n => ((NumericToken)n).Double));

        double[] Numbers(IToken token, string path) => [.. pdf.Get<ArrayToken>(token, path).Data.Select(n => ((NumericToken)n).Double)];
    }

    private const string Fading = "<linearGradient id='g'><stop stop-color='red'/><stop offset='1' stop-color='red' stop-opacity='0'/></linearGradient><rect width='50' height='100' fill='url(#g)'/>",
        ClippedByTwo = "<clipPath id='c'><circle r='50'/><circle cx='50' r='50'/></clipPath><rect width='90' height='90' clip-path='url(#c)'/>";

    /// <summary>
    /// macOS and iOS forget how a page has placed a picture as soon as it uses a mask, but not what the picture itself says. No
    /// validator and no other program notices. Seen on 28 December 2026: colours did not fade, and clipped parts were missing.
    /// </summary>
    [Theory, InlineData(Fading), InlineData(ClippedByTwo), InlineData("<g opacity='.5'><path d='M0 0h9'/>" + Fading + "</g>")]
    public void Pictures_with_masks_bring_their_place_with_them(string content)
    {
        using var pdf = Write(document =>
        {
            var page = document.BeginPage(200, 200);
            page.DrawImage(null, Picture(content), 20, 30, 40, 40);
            page.DrawImage(null, Picture(content), 100, 100, 50, 50);
            document.BeginPage(200, 200).DrawImage(null, Picture(content), 20, 30, 40, 40);
        });
        Assert.DoesNotContain(" cm", PdfInspector.Text(pdf.Get<StreamToken>(pdf.Catalog, "Pages/Kids/0/Contents")));
        var forms = pdf.Get<DictionaryToken>(pdf.Catalog, "Pages/Kids/0/Resources/XObject").Data;
        Assert.Equal(["Fm1", "Fm2"], forms.Keys.Order());
        Assert.Equal([0.4, 0, 0, -0.4, 20, 170], pdf.Get<ArrayToken>(pdf.Get(pdf.Catalog, "Pages/Kids/0/Resources/XObject/Fm1"), "Matrix").Data.Select(n => ((NumericToken)n).Double));
        Assert.Equal([0.5, 0, 0, -0.5, 100, 100], pdf.Get<ArrayToken>(pdf.Get(pdf.Catalog, "Pages/Kids/0/Resources/XObject/Fm2"), "Matrix").Data.Select(n => ((NumericToken)n).Double));

        // What is drawn is stored once, and has no matrix, which would be forgotten as well.
        var inside = forms.Values.Select(f => pdf.Get<DictionaryToken>(f, "Resources/XObject").Data["X1"]).ToList();
        Assert.Equal(inside[0], inside[1]);
        Assert.False(pdf.Get<StreamToken>(pdf.Catalog, "Pages/Kids/0/Resources/XObject/Fm1/Resources/XObject/X1").StreamDictionary.ContainsKey(NameToken.Create("Matrix")));
        Assert.Equal(forms["Fm1"], pdf.Get<DictionaryToken>(pdf.Catalog, "Pages/Kids/1/Resources/XObject").Data["Fm1"]);
    }

    [Fact]
    public void Pictures_with_masks_can_be_inside_others()
    {
        var inner = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"<svg viewBox='0 0 100 100' width='100' height='100' xmlns='http://www.w3.org/2000/svg'>{Fading}</svg>"));
        using var pdf = Write(document => document.BeginPage(200, 200).DrawImage(null, Picture($"<image x='10' y='20' width='50' height='50' href='data:image/svg+xml;base64,{inner}'/>"), 20, 30, 40, 40));
        var outside = pdf.Get<StreamToken>(pdf.Catalog, "Pages/Kids/0/Resources/XObject/Fm1/Resources/XObject/X1");
        Assert.Contains("0.5 0 0 0.5 10 20 cm", PdfInspector.Text(outside));
        Assert.False(pdf.Get<StreamToken>(outside, "Resources/XObject/X1").StreamDictionary.ContainsKey(NameToken.Create("Matrix")));
    }

    [Fact]
    public void Pages_with_transparent_pictures_say_how_to_mix_colours()
    {
        using var pdf = Write(document => document.BeginPage(200, 200).DrawImage(null, Picture("<g opacity='.5'><rect width='50' height='100'/><rect width='90' height='10' stroke='red' stroke-opacity='.3'/></g>"), 0, 0, 100, 100));
        Assert.Equal(("Transparency", "DeviceRGB"), (pdf.Name(pdf.Catalog, "Pages/Kids/0/Group/S"), pdf.Name(pdf.Catalog, "Pages/Kids/0/Group/CS")));
        var group = pdf.Get<StreamToken>(pdf.Catalog, "Pages/Kids/0/Resources/XObject/Fm1/Resources/XObject/X1");
        Assert.Equal("Transparency", pdf.Name(group, "Group/S"));
        Assert.Equal(0.3, pdf.Number(group, "Resources/ExtGState/G1/CA"));
        Assert.False(pdf.Get<DictionaryToken>(group, "Resources/ExtGState/G1").Data.ContainsKey("ca"));
    }

    /// <summary>Charts have thousands of lines in the same colour.</summary>
    [Fact]
    public void Settings_are_not_repeated()
    {
        using var pdf = Write(document => document.BeginPage(200, 200).DrawImage(null, Picture("<g fill='none' stroke='red' stroke-width='2'>" + string.Concat(Enumerable.Range(0, 50).Select(i => $"<path d='M0 {i}h5'/>")) + "</g>"), 0, 0, 100, 100));
        var lines = PdfInspector.Text(pdf.Get<StreamToken>(pdf.Catalog, "Pages/Kids/0/Resources/XObject/Fm1")).Split('\n');
        Assert.Single(lines, l => l.EndsWith(" RG", StringComparison.Ordinal));
        Assert.Single(lines, l => l.EndsWith(" w", StringComparison.Ordinal));
        Assert.Equal(50, lines.Count(l => l == "S"));
    }

    /// <summary>PDF/A allows 28 saved settings at the same time.</summary>
    [Fact]
    public void Deep_clipping_starts_new_forms()
    {
        var picture = Picture(string.Concat(Enumerable.Repeat("<svg x='1'>", 60)) + "<rect width='50' height='50'/>" + string.Concat(Enumerable.Repeat("</svg>", 60)));
        using var pdf = Write(document => document.BeginPage(200, 200).DrawImage(null, picture, 0, 0, 100, 100));
        var (form, count, clips) = (pdf.Get<StreamToken>(pdf.Catalog, "Pages/Kids/0/Resources/XObject/Fm1"), 0, 0);
        while (true)
        {
            var (depth, deepest) = (0, 0);
            foreach (var line in PdfInspector.Text(form).Split('\n'))
            {
                depth += line switch { "q" => 1, "Q" => -1, _ => 0 };
                deepest = Math.Max(deepest, depth);
                if (line == "W") clips++;
            }
            Assert.InRange(deepest, 0, 20);
            count++;
            if (!((DictionaryToken)pdf.Get(form, "Resources")).Data.ContainsKey("XObject")) break;
            form = pdf.Get<StreamToken>(form, "Resources/XObject/X1");
        }
        Assert.Equal((60, 3), (clips, count));
    }

    private static PdfInspector Write(Action<DocumentWriter> draw)
    {
        var stream = new MemoryStream();
        var document = new DocumentWriter(stream, SampleDocuments.Properties("Pictures", "en"));
        draw(document);
        document.Finish();
        return new PdfInspector(stream.ToArray());
    }
}
