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

        // Hardly visible.
        ["painting/stroke-dasharray/0-n-with-round-caps"] = "PDFium moves the dots by a pixel",
        ["painting/stroke-dasharray/path-length-zero-with-leading-zero-dash"] = "a path that claims to have no length",

        // Later tasks.
        ["painting/display/bBox-impact"] = "later",
        ["painting/display/none-on-clipPath"] = "later",
        ["painting/display/none-on-defs"] = "later",
        ["painting/display/none-on-linearGradient"] = "later",
        ["painting/display/none-on-tspan-1"] = "later",
        ["painting/display/none-on-tspan-2"] = "later",
        ["painting/fill/funcIRI-with-a-fallback-color"] = "later",
        ["painting/fill/linear-gradient-on-shape"] = "later",
        ["painting/fill/linear-gradient-on-text"] = "later",
        ["painting/fill/radial-gradient-on-shape"] = "later",
        ["painting/fill/radial-gradient-on-text"] = "later",
        ["painting/fill/valid-FuncIRI-with-a-fallback-ICC-color"] = "later",
        ["painting/stroke/gradient-with-objectBoundingBox-on-path-without-a-bbox-1"] = "later",
        ["painting/stroke/linear-gradient-on-text"] = "later",
        ["painting/stroke/linear-gradient"] = "later",
        ["painting/stroke/radial-gradient-on-text"] = "later",
        ["painting/stroke/radial-gradient"] = "later",
        ["painting/visibility/bbox-impact-1"] = "later",
        ["painting/visibility/bbox-impact-2"] = "later",
        ["painting/visibility/bbox-impact-3"] = "later",
        ["painting/visibility/collapse-on-tspan"] = "later",
        ["painting/visibility/hidden-on-tspan"] = "later",
        ["structure/defs/multiple-defs"] = "later",
        ["structure/defs/nested-defs"] = "later",
        ["structure/defs/out-of-order"] = "later",
        ["structure/defs/simple-case"] = "later",
        ["structure/defs/style-inheritance-on-text"] = "later",
        ["structure/svg/funcIRI-parsing"] = "later",
        ["structure/svg/funcIRI-with-invalid-characters"] = "later",
        ["structure/svg/funcIRI-with-quotes"] = "later",
        ["structure/svg/mixed-namespaces"] = "later",
        ["structure/symbol/with-size-on-use-and-relative-units"] = "later",
        ["structure/transform-origin/on-clippath-objectBoundingBox"] = "later",
        ["structure/transform-origin/on-clippath"] = "later",
        ["structure/transform-origin/on-gradient-object-bounding-box"] = "later",
        ["structure/transform-origin/on-gradient-user-space-on-use"] = "later",
        ["structure/transform-origin/on-image"] = "later",
        ["structure/transform-origin/on-text"] = "later",
        ["structure/use/complex-style-resolving-order"] = "later",
    };

    private static readonly string[] Folders =
    [
        "shapes/circle", "shapes/ellipse", "shapes/line", "shapes/path", "shapes/polygon", "shapes/polyline", "shapes/rect",
        "structure/defs", "structure/g", "structure/style", "structure/style-attribute", "structure/svg", "structure/switch", "structure/symbol", "structure/transform", "structure/transform-origin", "structure/use",
        "painting/color", "painting/display", "painting/fill", "painting/fill-rule", "painting/stroke", "painting/stroke-dasharray", "painting/stroke-dashoffset", "painting/stroke-linecap", "painting/stroke-linejoin",
        "painting/stroke-miterlimit", "painting/stroke-width", "painting/visibility",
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
                var share = DifferentPixels(expected, actual);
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

    /// <summary>The share of pixels that are clearly different, on white.</summary>
    private static double DifferentPixels(SKBitmap expected, SKBitmap actual)
    {
        if ((expected.Width, expected.Height) != (actual.Width, actual.Height)) return 1;
        var different = 0;
        for (var y = 0; y < expected.Height; y++)
        {
            for (var x = 0; x < expected.Width; x++)
            {
                var (e, a) = (OnWhite(expected.GetPixel(x, y)), OnWhite(actual.GetPixel(x, y)));
                if (Math.Abs(e.Red - a.Red) > MostDifference || Math.Abs(e.Green - a.Green) > MostDifference || Math.Abs(e.Blue - a.Blue) > MostDifference) different++;
            }
        }
        return (double)different / (expected.Width * expected.Height);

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
