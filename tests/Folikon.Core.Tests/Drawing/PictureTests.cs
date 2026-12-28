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
