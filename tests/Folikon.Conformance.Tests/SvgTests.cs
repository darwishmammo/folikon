using System.IO.Compression;
using System.Text;
using Folikon.Core.Documents;
using Folikon.Core.Drawing;
using Folikon.Tests.Shared;
using PDFtoImage;
using SkiaSharp;

namespace Folikon.Conformance.Tests;

/// <summary>
/// Draws the test files of resvg, a program that shows SVG files very precisely, and compares the pages with its
/// pictures. Files that look different are listed with the reason, and the list has to be complete and up to date.
/// </summary>
public class SvgTests
{
    /// <summary>How much a pixel may differ, and how many may differ more. Edges are always a bit different.</summary>
    private const int MostDifference = 48;
    private const double MostDifferentPixels = 0.01;

    /// <summary>What Folikon draws differently, and why.</summary>
    private static readonly Dictionary<string, string> Exceptions = new()
    {
        // Folikon follows the standard or browsers here, and resvg does not.
        ["painting/fill/icc-color"] = "the colour before a colour for printers counts",
        ["painting/fill/rgba-0-50percent-0-0.5"] = "browsers allow numbers together with percentages",
        ["painting/stroke-width/negative"] = "browsers ignore the wrong width and use the usual one",
        ["painting/fill/valid-FuncIRI-with-a-fallback-ICC-color"] = "the gradient is there, so nothing else is needed",
        ["paint-servers/linearGradient/gradientTransform=none-via-href"] = "'none' is a valid transformation",
        ["paint-servers/linearGradient/invalid-gradientTransform"] = "makes everything infinitely small, which has no meaning",
        ["paint-servers/radialGradient/invalid-gradientTransform"] = "makes everything infinitely small, which has no meaning",
        ["paint-servers/radialGradient/focal-point-correction"] = "a focus outside of the circle is moved to its edge, as SVG 1.1 asks for",
        ["paint-servers/radialGradient/fr=0.5"] = "a focus as large as the circle has no meaning",
        ["paint-servers/radialGradient/fr=0.7"] = "a focus larger than the circle has no meaning",
        ["shapes/rect/q-values"] = "browsers know this unit",
        ["shapes/rect/rem-values"] = "browsers know this unit",
        ["shapes/rect/vi-and-vb-values"] = "browsers know this unit",
        ["shapes/rect/vmin-and-vmax-values"] = "browsers know this unit",
        ["shapes/rect/vw-and-vh-values"] = "browsers know this unit",
        ["structure/style-attribute/non-presentational-attribute"] = "SVG 2 allows sizes in style sheets",
        ["structure/style/non-presentational-attribute"] = "SVG 2 allows sizes in style sheets",
        ["structure/symbol/with-transform"] = "SVG 2 allows it",

        // Not in version 1.
        ["painting/color/recursive-nested-context"] = "colours from the place where an element is used (context-fill)",
        ["painting/color/recursive-nested-context-without-color"] = "colours from the place where an element is used (context-fill)",
        ["painting/fill/pattern-on-shape"] = "pattern",
        ["painting/fill/pattern-on-text"] = "pattern",
        ["painting/stroke/pattern"] = "pattern",
        ["painting/stroke/pattern-on-text"] = "pattern",
        ["structure/transform-origin/on-pattern-object-bounding-box"] = "pattern",
        ["structure/transform-origin/on-pattern-user-space-on-use"] = "pattern",
        ["structure/transform-origin/on-text-path"] = "text on a path",
        ["painting/display/none-on-tref"] = "text from another element (tref), which SVG 2 has removed",
        ["structure/style/attribute-selector"] = "selectors for attributes",
        ["structure/svg/not-UTF-8-encoding"] = "encodings of old computers; the error names the encoding",

        // An error is better than a guess: the page needs to know how large the picture is.
        ["structure/svg/negative-size"] = "no size",
        ["structure/svg/no-size"] = "no size",
        ["structure/svg/zero-size"] = "no size",

        ["paint-servers/linearGradient/color-interpolation=linearRGB"] = "gradients that are mixed in another way (linearRGB)",
        ["paint-servers/linearGradient/color-interpolation=linearRGB-on-parent"] = "gradients that are mixed in another way (linearRGB)",
        ["paint-servers/linearGradient/color-interpolation=linearRGB-with-stop-opacity"] = "gradients that are mixed in another way (linearRGB)",
        ["paint-servers/linearGradient/attributes-via-xlink-href-from-radialGradient"] = "repeating gradients",
        ["paint-servers/linearGradient/recursive-xlink-href-into-loop"] = "repeating gradients",
        ["paint-servers/linearGradient/recursive-xlink-href-into-loop-long-chain"] = "repeating gradients",
        ["paint-servers/linearGradient/spreadMethod=reflect"] = "repeating gradients",
        ["paint-servers/linearGradient/spreadMethod=repeat"] = "repeating gradients",
        ["paint-servers/radialGradient/attributes-via-xlink-href-complex-order"] = "repeating gradients",
        ["paint-servers/radialGradient/attributes-via-xlink-href-from-linearGradient"] = "repeating gradients",
        ["paint-servers/radialGradient/spreadMethod=reflect"] = "repeating gradients",
        ["paint-servers/radialGradient/spreadMethod=repeat"] = "repeating gradients",
        ["painting/fill-opacity/with-pattern"] = "pattern",
        ["painting/stroke-opacity/with-pattern"] = "pattern",
        ["structure/image/embedded-gif"] = "GIF images",
        ["structure/image/embedded-webp"] = "WebP images",

        // Hardly visible.
        ["painting/stroke-dasharray/0-n-with-round-caps"] = "PDFium moves the dots by a pixel",
        ["painting/stroke-dasharray/path-length-zero-with-leading-zero-dash"] = "a path that claims to have no length",

        // Later tasks.
        ["masking/clipPath/clip-path-with-transform-on-text"] = "later",
        ["masking/clipPath/clipping-with-complex-text-1"] = "later",
        ["masking/clipPath/clipping-with-complex-text-2"] = "later",
        ["masking/clipPath/clipping-with-complex-text-and-clip-rule"] = "later",
        ["masking/clipPath/clipping-with-text"] = "later",
        ["painting/display/none-on-tspan-1"] = "later",
        ["painting/display/none-on-tspan-2"] = "later",
        ["painting/fill-opacity/on-text"] = "later",
        ["painting/fill/linear-gradient-on-text"] = "later",
        ["painting/fill/radial-gradient-on-text"] = "later",
        ["painting/stroke-opacity/on-text"] = "later",
        ["painting/stroke/linear-gradient-on-text"] = "later",
        ["painting/stroke/radial-gradient-on-text"] = "later",
        ["painting/visibility/bbox-impact-3"] = "later",
        ["painting/visibility/collapse-on-tspan"] = "later",
        ["painting/visibility/hidden-on-tspan"] = "later",
        ["structure/defs/style-inheritance-on-text"] = "later",
        ["structure/image/embedded-svg-with-text"] = "later",
        ["structure/svg/mixed-namespaces"] = "later",
        ["structure/transform-origin/on-text"] = "later",
    };

    private static readonly string[] Folders =
    [
        "shapes/circle", "shapes/ellipse", "shapes/line", "shapes/path", "shapes/polygon", "shapes/polyline", "shapes/rect",
        "structure/defs", "structure/g", "structure/style", "structure/style-attribute", "structure/svg", "structure/switch", "structure/symbol", "structure/transform", "structure/transform-origin", "structure/use",
        "painting/color", "painting/display", "painting/fill", "painting/fill-rule", "painting/stroke", "painting/stroke-dasharray", "painting/stroke-dashoffset", "painting/stroke-linecap", "painting/stroke-linejoin",
        "painting/stroke-miterlimit", "painting/stroke-width", "painting/visibility", "painting/opacity", "painting/fill-opacity", "painting/stroke-opacity",
        "paint-servers/linearGradient", "paint-servers/radialGradient", "paint-servers/stop", "paint-servers/stop-color", "paint-servers/stop-opacity", "masking/clipPath", "masking/clip-rule", "structure/image",
    ];

    [Fact]
    public void Looks_like_the_reference()
    {
        var folder = Environment.GetEnvironmentVariable("FOLIKON_SVG_DIFFERENCES");
        var problems = new List<string>();
        using var archive = ZipFile.OpenRead(Path.Combine(AppContext.BaseDirectory, "svg", "resvg.zip"));
        var files = archive.Entries.Where(e => e.FullName.EndsWith(".svg", StringComparison.Ordinal) && Folders.Contains(Path.GetDirectoryName(e.FullName)!.Replace('\\', '/')))
            .Select(e => (Name: e.FullName[..^4], Svg: Read(e), Reference: Read(archive.GetEntry(e.FullName[..^4] + ".png")!))).ToList();
        Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = TestContext.Current.CancellationToken }, file =>
        {
            using var expected = SKBitmap.Decode(file.Reference);
            var problem = "";
            try
            {
                using var actual = Render(file.Svg, expected.Width, expected.Height);
                // Readers enlarge small images in their own ways, so only squares of several pixels are compared there.
                var share = DifferentPixels(expected, actual, size: file.Name.Contains("image", StringComparison.Ordinal) ? 15 : 1);
                if (share > MostDifferentPixels)
                {
                    problem = $"{100 * share:0.0} % of the pixels are different";
                    if (folder is not null) Save(folder, file.Name, expected, actual);
                }
            }
            catch (FolikonException e) { problem = e.Message; }

            var isException = Exceptions.ContainsKey(file.Name);
            if (problem.Length > 0 != isException)
                lock (problems) problems.Add(isException ? $"{file.Name} looks right now. Remove it from the list." : $"{file.Name}: {problem}");
        });
        Assert.True(problems.Count == 0, $"{problems.Count} of {files.Count} files:\n{string.Join("\n", problems.Order(StringComparer.Ordinal))}");
        Assert.True(files.Count > 300);
        Assert.All(Exceptions.Keys.Where(k => Folders.Contains(k[..k.LastIndexOf('/')])), k => Assert.Contains(files, f => f.Name == k));
    }

    [Fact]
    public void The_comparison_notices_small_mistakes()
    {
        static byte[] Svg(int x, string more = "") => Encoding.UTF8.GetBytes($"<svg viewBox='0 0 200 200' xmlns='http://www.w3.org/2000/svg'><rect x='{x}' y='20' width='160' height='160' fill='green' {more}/></svg>");
        using var usual = Render(Svg(20), 300, 300);
        using var moved = Render(Svg(22), 300, 300);
        using var stroked = Render(Svg(20, "stroke='black'"), 300, 300);
        using var same = Render(Svg(20), 300, 300);
        Assert.Equal(0, DifferentPixels(usual, same));
        Assert.All([moved, stroked], other => Assert.True(DifferentPixels(usual, other) > MostDifferentPixels));
    }

    /// <summary>Without a group, the place where the squares overlap would be darker.</summary>
    [Fact]
    public void Overlapping_shapes_in_a_group_fade_together()
    {
        using var page = Render(Svg("<g opacity='.5'><rect x='10' y='10' width='50' height='50' fill='red'/><rect x='40' y='40' width='50' height='50' fill='red'/></g>"), 100, 100);
        Assert.All([(20, 20), (50, 50), (80, 80)], p => AssertColor(new(255, 127, 127), page.GetPixel(p.Item1, p.Item2)));
        using var alone = Render(Svg("<g fill-opacity='.5'><rect x='10' y='10' width='50' height='50' fill='red'/><rect x='40' y='40' width='50' height='50' fill='red'/></g>"), 100, 100);
        AssertColor(new(255, 64, 64), alone.GetPixel(50, 50));
    }

    [Fact]
    public void Transparent_stops_show_what_is_behind_them()
    {
        const string gradient = "<linearGradient id='g'><stop offset='0' stop-color='red' stop-opacity='0'/><stop offset='1' stop-color='red'/></linearGradient>";
        foreach (var shape in new[] { "<rect width='100' height='100' fill='url(#g)'/>", "<path d='M0 0h100v100H0z' stroke='url(#g)' stroke-width='60' fill='none'/>", "<g opacity='1'><g clip-path='url(#c)'><rect width='100' height='100' fill='url(#g)'/></g></g>" })
        {
            using var page = Render(Svg($"{gradient}<clipPath id='c'><circle cx='50' cy='50' r='90'/></clipPath><rect width='100' height='100' fill='#00C800'/>{shape}"), 100, 100);
            Assert.All([5, 25, 75, 95], x => AssertColor(new((byte)(2.55 * (x + 0.5)), (byte)(200 - 2 * (x + 0.5)), 0), page.GetPixel(x, 10)));
        }
    }

    /// <summary>What is visible through several overlapping shapes, some with holes.</summary>
    [Fact]
    public void Clipping_paths_of_several_shapes_are_united()
    {
        using var page = Render(Svg("""
            <clipPath id="a"><rect x="10" y="10" width="40" height="40"/><path d="M30 30v40h40v-40z"/><path clip-rule="evenodd" d="M70 70h25v25h-25z M75 75h15v15h-15z"/></clipPath>
            <rect width="100" height="100" fill="red" clip-path="url(#a)"/>
            """), 100, 100);
        Assert.All([(20, 20), (40, 40), (60, 60), (72, 72)], p => AssertColor(new(255, 0, 0), page.GetPixel(p.Item1, p.Item2)));
        Assert.All([(5, 5), (60, 20), (82, 82), (98, 98)], p => AssertColor(new(255, 255, 255), page.GetPixel(p.Item1, p.Item2)));
    }

    private static byte[] Svg(string content) => Encoding.UTF8.GetBytes($"<svg viewBox='0 0 100 100' xmlns='http://www.w3.org/2000/svg'>{content}</svg>");

    private static void AssertColor(SKColor expected, SKColor actual) => Assert.True(
        Math.Abs(expected.Red - actual.Red) <= 3 && Math.Abs(expected.Green - actual.Green) <= 3 && Math.Abs(expected.Blue - actual.Blue) <= 3, $"Expected {expected} but found {actual}.");

    private static byte[] Read(ZipArchiveEntry entry)
    {
        lock (entry.Archive)
        {
            using var stream = entry.Open();
            var result = new MemoryStream();
            stream.CopyTo(result);
            return result.ToArray();
        }
    }

    private static SKBitmap Render(byte[] svg, int width, int height, Action<Diagnostic>? report = null)
    {
        var picture = VectorPicture.Load(svg, report ?? (_ => { }));
        var pdf = new MemoryStream();
        var document = new DocumentWriter(pdf, SampleDocuments.Properties("SVG", "en"));
        document.BeginPage(width, height).DrawImage(null, picture, 0, 0, width, height);
        document.Finish();
        lock (typeof(Conversion)) return Conversion.ToImage(pdf.ToArray(), page: 0, options: new RenderOptions(Dpi: 72));
    }

    /// <summary>The share of pixels that are clearly different, on white. With a size, squares of so many pixels count as one.</summary>
    private static double DifferentPixels(SKBitmap expected, SKBitmap actual, int size = 1)
    {
        if ((expected.Width, expected.Height) != (actual.Width, actual.Height)) return 1;
        var (different, all) = (0, 0);
        for (var y = 0; y + size <= expected.Height; y += size)
        {
            for (var x = 0; x + size <= expected.Width; x += size)
            {
                var (red, green, blue) = (0, 0, 0);
                for (var i = 0; i < size * size; i++)
                {
                    var (e, a) = (OnWhite(expected.GetPixel(x + i % size, y + i / size)), OnWhite(actual.GetPixel(x + i % size, y + i / size)));
                    (red, green, blue) = (red + e.Red - a.Red, green + e.Green - a.Green, blue + e.Blue - a.Blue);
                }
                all++;
                if (Math.Max(Math.Abs(red), Math.Max(Math.Abs(green), Math.Abs(blue))) > MostDifference * size * size) different++;
            }
        }
        return (double)different / all;

        static (int Red, int Green, int Blue) OnWhite(SKColor c) => (Mix(c.Red, c.Alpha), Mix(c.Green, c.Alpha), Mix(c.Blue, c.Alpha));
        static int Mix(int value, int alpha) => (value * alpha + 255 * (255 - alpha)) / 255;
    }

    /// <summary>For people: the reference on the left, the page on the right.</summary>
    private static void Save(string folder, string name, SKBitmap expected, SKBitmap actual)
    {
        using var both = new SKBitmap(expected.Width + actual.Width + 10, Math.Max(expected.Height, actual.Height));
        using (var canvas = new SKCanvas(both))
        {
            canvas.Clear(SKColors.White);
            canvas.DrawBitmap(expected, 0, 0, default(SKSamplingOptions));
            canvas.DrawRect(expected.Width, 0, 10, both.Height, new SKPaint { Color = SKColors.Magenta });
            canvas.DrawBitmap(actual, expected.Width + 10, 0, default(SKSamplingOptions));
        }
        Directory.CreateDirectory(folder);
        using var file = File.Create(Path.Combine(folder, name.Replace('/', '_') + ".png"));
        both.Encode(file, SKEncodedImageFormat.Png, 100);
    }
}
