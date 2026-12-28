using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using Folikon.Core.Documents;
using Folikon.Core.Drawing;
using Folikon.Tests.Shared;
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
        // Up to the limit they work, also on the small stack of a thread.
        var deep = Start + string.Concat(Enumerable.Repeat("<g opacity='0.99'>", 900)) + "<rect width='9' height='9'/>" + string.Concat(Enumerable.Repeat("</g>", 900)) + "</svg>";
        AssertHarmless(deep);
        // Deep through references.
        var chain = new StringBuilder(Start).Append("<rect id='l0' width='9' height='9'/>");
        for (var level = 1; level <= 5000; level++) chain.Append($"<g id='l{level}'><use href='#l{level - 1}'/></g>");
        AssertHarmless(chain.Append("</svg>").ToString().Replace("</svg>", "<use href='#l5000'/></svg>", StringComparison.Ordinal));
    }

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
    [InlineData("<circle r='1e160'/>"), InlineData("<rect width='NaN' height='Infinity'/>"), InlineData("<svg viewBox='0 0 1e-300 1e300'><rect width='9' height='9'/></svg>"), InlineData("<path stroke='red' stroke-dasharray='1e308 1e308' d='M0 0h5'/>"), InlineData("<g font-size='1e200'><rect width='1e200em' height='5'/></g>")]
    public void Extreme_numbers_give_a_file_that_can_be_opened(string content)
    {
        var picture = Picture(content);
        var pdf = Write(picture);
        using var inspector = new PdfInspector(pdf);
        Assert.Equal(1, inspector.Pdf.NumberOfPages);
        Assert.DoesNotContain("E+", Encoding.Latin1.GetString(pdf));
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
        Measure(() =>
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
        Measure(() => Assert.Contains(hint, Assert.Throws<ImageException>(() => VectorPicture.Load(file, _ => { })).Message));
    }

    /// <summary>Runs on a thread with the smallest usual stack, and watches time and memory.</summary>
    private static void Measure(Action action)
    {
        const long mostMemory = 100_000_000;
        var (most, before, failure, isDone) = (0L, GC.GetTotalMemory(forceFullCollection: true), (Exception?)null, false);
        // Only what is really in use counts, not what is waiting to be cleaned up.
        var watcher = new Thread(() => { while (!Volatile.Read(ref isDone)) { GC.Collect(); most = Math.Max(most, GC.GetTotalMemory(false) - before); Thread.Sleep(5); } });
        var worker = new Thread(() => { try { action(); } catch (Exception e) { failure = e; } }, maxStackSize: 1024 * 1024);
        var clock = Stopwatch.StartNew();
        watcher.Start();
        worker.Start();
        worker.Join();
        var elapsed = clock.Elapsed;
        Volatile.Write(ref isDone, true);
        watcher.Join();
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
        Assert.True(elapsed < TimeSpan.FromSeconds(5), $"Took {elapsed}.");
        TestContext.Current.TestOutputHelper?.WriteLine($"{elapsed.TotalSeconds:0.00} s, {most / 1e6:0} MB");
        Assert.True(most < mostMemory, $"Used {most / 1e6:0} MB.");
    }
}

[CollectionDefinition(nameof(HostileSvgTests), DisableParallelization = true)]
public class HostileSvgCollection;
