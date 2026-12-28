using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Folikon.Core.Documents;
using Folikon.Core.Drawing;
using Folikon.Tests.Shared;
using UglyToad.PdfPig.Tokens;
using static Folikon.Core.Tests.Images.Svg.SvgTest;

namespace Folikon.Core.Tests.Images.Svg;

/// <summary>
/// Review focus: files that were made to break programs. Each one gives an error or a picture, within a few seconds and
/// without filling the memory.
/// </summary>
[Collection(nameof(HostileSvgTests))]
public class HostileSvgTests
{
    private const string Start = "<svg viewBox='0 0 100 100' xmlns='http://www.w3.org/2000/svg'>";
    private const string Gradient = "<radialGradient id='g' gradientUnits='userSpaceOnUse' ", Stops = "><stop stop-color='red'/><stop offset='1' stop-color='blue'/>", Shape = "<rect width='9' height='9' fill='url(#g)'/>", Colours = Stops + "</radialGradient>" + Shape;

    [Fact]
    public void Elements_that_contain_themselves_end()
    {
        AssertHarmless(Start + "<use id='a' href='#a'/><rect width='9' height='9'/></svg>", steps: 1);
        AssertHarmless(Start + "<g id='a'><use href='#b'/></g><g id='b'><use href='#a'/><rect width='9' height='9'/></g></svg>");
        AssertHarmless(Start + "<g id='a'><g><use href='#a'/></g></g></svg>", steps: 0);
        AssertHarmless("<svg id='a' viewBox='0 0 9 9' xmlns='http://www.w3.org/2000/svg'><use href='#a'/><symbol id='s'><use href='#s'/></symbol><use href='#s'/></svg>", steps: 0);
        AssertHarmless(Start + "<rect width='9' height='9' opacity='inherit' fill='inherit'/></svg>", steps: 1);
    }

    /// <summary>10 to the power of 30 copies.</summary>
    [Fact]
    public void Repetitions_of_repetitions_are_refused()
    {
        foreach (var innermost in new[] { "<rect id='l0' width='9' height='9'/>", "<g id='l0'/>" })
        {
            var svg = new StringBuilder(Start).Append("<defs>").Append(innermost);
            for (var level = 1; level <= 30; level++) svg.Append($"<g id='l{level}'>").Insert(svg.Length, $"<use href='#l{level - 1}'/>", 10).Append("</g>");
            AssertRefused("250,000", svg.Append("</defs><use href='#l30'/></svg>").ToString());
        }
    }

    [Fact]
    public void Very_deep_files_are_refused()
    {
        AssertRefused("1000", Start + string.Concat(Enumerable.Repeat("<g>", 100_000)));
        // Far more than any drawing has works, also on the small stack of a thread.
        AssertHarmless(Nested("<g>", 300), steps: 1);
        // Deep through references.
        var chain = new StringBuilder(Start).Append("<rect id='l0' width='9' height='9'/>");
        for (var level = 1; level <= 5000; level++) chain.Append($"<g id='l{level}'><use href='#l{level - 1}'/></g>");
        AssertHarmless(chain.Append("</svg>").ToString().Replace("</svg>", "<use href='#l5000'/></svg>", StringComparison.Ordinal));
    }

    /// <summary>Chrome and Edge show nothing at all if more than 40 pieces of a PDF are inside each other. An error is better than that.</summary>
    [Fact]
    public void Effects_inside_each_other_have_a_limit()
    {
        const string several = "<clipPath id='c'><circle r='70'/><circle r='60'/></clipPath>", one = "<clipPath id='c'><circle r='70'/></clipPath>";
        AssertHarmless(Nested("<g opacity='.9'><rect width='1' height='1'/>", 33), steps: 1);
        AssertRefused("inside each other", Nested("<g opacity='.9'><rect width='1' height='1'/>", 34));
        AssertHarmless(Nested("<g clip-path='url(#c)'>", 33, several), steps: 1);
        AssertRefused("inside each other", Nested("<g clip-path='url(#c)'>", 34, several));
        AssertHarmless(Nested("<g clip-path='url(#c)'>", 100, one), steps: 1);
        AssertRefused("inside each other", Nested("<g clip-path='url(#c)'>", 101, one));
    }

    private static string Nested(string group, int count, string before = "") =>
        Start + before + string.Concat(Enumerable.Repeat(group, count)) + "<rect width='9' height='9'/>" + string.Concat(Enumerable.Repeat("</g>", count)) + "</svg>";

    [Fact]
    public void Entities_cannot_fill_the_memory_or_read_files()
    {
        var entities = string.Concat(Enumerable.Range(1, 9).Select(i => $"<!ENTITY e{i} '{string.Concat(Enumerable.Repeat($"&e{i - 1};", 10))}'>"));
        AssertRefused("cannot be read", $"<!DOCTYPE svg [<!ENTITY e0 'aaaaaaaaaa'>{entities}]>{Start}<style>&e9;</style></svg>");
        AssertRefused("cannot be read", $"<!DOCTYPE svg [<!ENTITY a '&b;'><!ENTITY b '&a;'>]>{Start}<style>&a;</style></svg>");

        var secret = Path.GetTempFileName();
        File.WriteAllText(secret, "#FF0000");
        try
        {
            var address = new Uri(secret).AbsoluteUri;
            foreach (var svg in new[] { $"<!DOCTYPE svg [<!ENTITY x SYSTEM '{address}'>]>{Start}<style>rect{{fill:&x;}}</style><rect width='9' height='9'/></svg>", $"<!DOCTYPE svg SYSTEM '{address}'>{Start}<rect width='9' height='9'/></svg>" })
            {
                try { Assert.Equal("#000000", Colors(Load(svg))); }
                catch (ImageException e) { Assert.DoesNotContain("#FF0000", e.Message); }
            }
        }
        finally { File.Delete(secret); }

        // Illustrator writes its namespaces like this.
        Assert.Equal("#FF0000", Colors(Load("<!DOCTYPE svg PUBLIC '-//W3C//DTD SVG 1.1//EN' 'http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd' [<!ENTITY ns_svg 'http://www.w3.org/2000/svg'>]><svg xmlns='&ns_svg;' viewBox='0 0 9 9'><rect width='9' height='9' fill='red'/></svg>")));
    }

    [Fact]
    public void Too_many_points_are_refused()
    {
        AssertRefused("10 million characters", Start + "<path d='M0 0" + string.Concat(Enumerable.Repeat("L1 1", 10_000_000)) + "'/></svg>");
        AssertRefused("2 million points", Start + "<path d='M0 0" + string.Concat(Enumerable.Repeat("h1", 4_900_000)) + "'/></svg>");
        AssertHarmless(Start + "<polygon points='" + string.Concat(Enumerable.Repeat("1 1 ", 1_900_000)) + "'/></svg>");
        AssertRefused("2 million points", Start + "<path id='p' d='M0 0" + string.Concat(Enumerable.Repeat("L1 1", 100_000)) + "'/>" + string.Concat(Enumerable.Repeat("<use href='#p'/>", 1000)) + "</svg>");
        AssertRefused("500,000 elements", Start + string.Concat(Enumerable.Repeat("<g/>", 600_000)) + "</svg>");
    }

    [Fact]
    public void Compressed_files_have_a_limit_too()
    {
        static byte[] Zip(byte[] content)
        {
            var result = new MemoryStream();
            using (var gzip = new GZipStream(result, CompressionLevel.SmallestSize)) gzip.Write(content);
            return result.ToArray();
        }
        var good = Zip(Encoding.UTF8.GetBytes(Start + "<rect width='9' height='9' fill='red'/></svg>"));
        Assert.Equal("#FF0000", Colors(VectorPicture.Load(good, _ => { })));
        Assert.Contains("million characters", Assert.Throws<ImageException>(() => VectorPicture.Load(Zip(new byte[200_000_000]), _ => { })).Message);
        Assert.Throws<ImageException>(() => VectorPicture.Load(good[..^20], _ => { }));
        Assert.Throws<ImageException>(() => VectorPicture.Load(new byte[] { 0x1F, 0x8B, 1, 2, 3 }, _ => { }));
    }

    [Theory]
    [InlineData("width='1e300' height='1e300'"), InlineData("width='NaN' height='5'"), InlineData("width='-5' height='5'"), InlineData("width='0' height='5'"), InlineData("viewBox='0 0 0 0'"), InlineData("viewBox='1 2 3'"), InlineData("width='100%' height='100%'"), InlineData("")]
    public void Pictures_need_a_reasonable_size(string attributes)
    {
        var message = Assert.Throws<ImageException>(() => Load($"<svg xmlns='http://www.w3.org/2000/svg' {attributes}><rect width='9' height='9'/></svg>")).Message;
        Assert.Contains(attributes.Contains("e300", StringComparison.Ordinal) ? "1,000,000" : "viewBox", message);
    }

    [Theory]
    [InlineData("<rect width='1e300' height='1e300'/>"), InlineData("<rect x='1e308' width='9' height='9' transform='scale(1e30)'/>"), InlineData("<g transform='scale(1e200)'><g transform='scale(1e200)'><rect width='9' height='9'/></g></g>")]
    [InlineData("<g transform='scale(1e-200)'><rect width='9' height='9' stroke='red'/></g>"), InlineData("<path d='M1e300 1e300 L-1e300 1e300' stroke='red' stroke-width='1e300' stroke-dasharray='1e-300'/>"), InlineData("<path d='M0 0A1e200 1e-200 1e200 1 1 5 5' stroke='red'/>")]
    [InlineData(Gradient + "cx='4' cy='4' r='4' fx='1e308'" + Colours), InlineData(Gradient + "cx='1e200' cy='4' r='1e60'" + Colours), InlineData(Gradient + "cx='1e308' cy='-1e308' r='1e308' fr='1e307'" + Colours), InlineData(Gradient + "cx='1e14' cy='1e14' r='1e-9'" + Colours)]
    [InlineData("<linearGradient id='g' gradientUnits='userSpaceOnUse' x1='-1e308' x2='1e308' gradientTransform='scale(1e8)'" + Stops + "</linearGradient>" + Shape), InlineData("<linearGradient id='g' x1='-1e308%' x2='1e30'" + Stops + "</linearGradient>" + Shape)]
    [InlineData("<text font-size='1' y='5' letter-spacing='1e8' word-spacing='-1e30'>a b c</text>"), InlineData("<text x='1e300' y='-1e300' dx='1e30' stroke='red' stroke-width='1e200'>a<tspan x='5'>b</tspan></text>")]
    [InlineData("<path d='M1e14 1e14l1e14 9' stroke='red' stroke-dasharray='1' transform='scale(2 1)'/>"), InlineData("<path d='M3e9 0h9' stroke='red' transform='scale(1e3 1e-3)'/>")]
    [InlineData("<circle r='1e160'/>"), InlineData("<rect width='NaN' height='Infinity'/>"), InlineData("<svg viewBox='0 0 1e-300 1e300'><rect width='9' height='9'/></svg>"), InlineData("<path stroke='red' stroke-dasharray='1e308 1e308' d='M0 0h5'/>"), InlineData("<g font-size='1e200'><rect width='1e200em' height='5'/></g>")]
    public void Extreme_numbers_give_a_file_that_can_be_opened(string content)
    {
        var picture = Picture(content);
        var pdf = Write(picture);
        using var inspector = new PdfInspector(pdf);
        Assert.Equal(1, inspector.Pdf.NumberOfPages);
        // No exponents, and no integers that need more than 32 bits.
        var drawing = PdfInspector.Text(inspector.Get<StreamToken>(inspector.Catalog, "Pages/Kids/0/Resources/XObject/Fm1"));
        Assert.DoesNotMatch(@"\dE", drawing);
        Assert.All(Regex.Matches(drawing, @"(?<![\d.])\d{10,}(?![\d.])"), n => Assert.InRange(decimal.Parse(n.Value, CultureInfo.InvariantCulture), 0, int.MaxValue));
    }

    /// <summary>Real files with a few wrong bytes, as they come from damaged disks and bad programs.</summary>
    [Fact]
    public void Damaged_charts_never_cause_other_errors()
    {
        var random = new Random(1);
        var chart = Encoding.UTF8.GetBytes(Start + "<style>.a{fill:none;stroke:#1F4E79;stroke-width:2} .b,.c>rect{fill:rgb(20,30,40)}</style><defs><clipPath id='c'><rect width='90' height='90'/></clipPath></defs><g class='c' transform='translate(5 5) rotate(3)' clip-path='url(#c)'>"
            + string.Concat(Enumerable.Range(0, 20).Select(i => $"<rect x='{4 * i}' y='{90 - 3 * i}' width='3.5' height='{3 * i}'/><path class='a' d='M{i} 5c1-2 3 4 5 6s.5.5 1 1a2 3 10 0 1 4 4z'/><circle class='b' cx='{i}%' cy='1em' r='.2in' opacity='.5'/>")) + "</g></svg>");
        var (pictures, refused) = (0, 0);
        for (var i = 0; i < 500; i++)
        {
            var copy = (byte[])chart.Clone();
            // Wrong letters and digits often leave a file that can still be read, and then its values are strange.
            for (var j = 0; j < 5; j++) copy[random.Next(copy.Length)] = i % 4 == 0 ? (byte)random.Next(256) : (byte)"0123456789.-eE%#MmLlaAzZcChH ,;:()"[random.Next(34)];
            try
            {
                Write(VectorPicture.Load(copy, _ => { }));
                pictures++;
            }
            catch (ImageException) { refused++; }
        }
        Assert.True(pictures > 20 && refused > 20, $"{pictures} pictures, {refused} errors.");
    }

    private static byte[] Write(VectorPicture picture)
    {
        var stream = new MemoryStream();
        var document = new DocumentWriter(stream, SampleDocuments.Properties("SVG", "en"));
        document.BeginPage(200, 200).DrawImage(null, picture, 0, 0, 200, 200);
        document.Finish();
        return stream.ToArray();
    }

    private static void AssertHarmless(string svg, int? steps = null)
    {
        Limits.Check(() =>
        {
            try
            {
                var picture = Load(svg);
                if (steps is { } expected) Assert.Equal(expected, picture.Steps.Count);
                Write(picture);
            }
            catch (ImageException) when (steps is null) { }
        });
    }

    private static void AssertRefused(string hint, string svg)
    {
        var file = Encoding.UTF8.GetBytes(svg);
        Limits.Check(() => Assert.Contains(hint, Assert.Throws<ImageException>(() => VectorPicture.Load(file, _ => { })).Message));
    }
}

[CollectionDefinition(nameof(HostileSvgTests), DisableParallelization = true)]
public class HostileSvgCollection;
