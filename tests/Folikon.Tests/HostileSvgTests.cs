using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Folikon.Core.Tests;

namespace Folikon.Tests;

/// <summary>
/// Small SVG files that would need hours or gigabytes, or end the whole program, if only their elements were counted.
/// Each one becomes a picture or an <see cref="ImageException"/> within a few seconds, until the PDF is saved.
/// </summary>
[Collection(nameof(HostileSvgTests))]
public partial class HostileSvgTests
{
    private const string Start = "<svg viewBox='0 0 100 100' xmlns='http://www.w3.org/2000/svg'>", End = "</svg>", Rect = "<rect width='9' height='9'/>";

    private static readonly Dictionary<string, Func<string>> Files = new(StringComparer.Ordinal)
    {
        // Things inside things, where the stack could end.
        ["colours for the case that a colour is missing"] = () => $"<rect width='9' height='9' fill='{Repeat("url() ", 100_000)}'/>",
        ["clipping paths with clipping paths"] = () => Each(3000, i => $"<clipPath id='c{i}' clip-path='url(#c{i + 1})'>{Rect}</clipPath>") + "<rect width='9' height='9' clip-path='url(#c0)'/>",
        ["shapes with clipping paths in clipping paths"] = () => Each(3000, i => $"<clipPath id='c{i}'><rect width='9' height='9' clip-path='url(#c{i + 1})'/></clipPath>") + "<rect width='9' height='9' clip-path='url(#c0)'/>",
        ["effects inside effects"] = () => Nested("<g opacity='.5' clip-path='url(#c)'>", 990, Rect + Rect, "</g>") + "<clipPath id='c'><rect width='9' height='9'/><circle r='9'/></clipPath>",
        ["text inside text"] = () => $"<text>{Nested("<tspan>", 990, "a", "</tspan>")}</text>",

        // Long values that each repetition reads or stores again.
        ["dashes"] = () => $"<path id='x' d='M0 0h9' stroke='red' stroke-dasharray='{Repeat("1 ", 30_000)}'/>" + Tree(4),
        ["dashes around letters"] = () => $"<text x='{Repeat("1 ", 50_000)}' stroke='red' stroke-dasharray='{Repeat("1 ", 30_000)}'>{Repeat("a", 50_000)}</text>",
        ["5,000 colours"] = () => Gradient(5000, 1) + "<rect id='x' width='9' height='9' fill='url(#g)'/>" + Tree(4),
        ["1,000 colours"] = () => Gradient(1000, 1) + "<rect id='x' width='9' height='9' fill='url(#g)'/>" + Tree(4),
        ["transparent colours"] = () => Gradient(1000, 0.5) + "<rect id='x' width='9' height='9' fill='url(#g)' fill-opacity='.7' stroke='url(#g)'/>" + Tree(4),
        ["colours of turned letters"] = () => Gradient(1000, 0.5) + $"<text rotate='5' fill='url(#g)'>{Repeat("a", 50_000)}</text>",
        ["declarations"] = () => $"<rect id='x' width='9' height='9' style='{Repeat("fill:red;", 30_000)}'/>" + Tree(4),
        ["different declarations"] = () => $"<rect id='x' width='9' height='9' style='{Each(30_000, i => $"a{i}:b;")}'/>" + Tree(4),
        ["declarations of a rule"] = () => $"<style>rect{{{Repeat("fill:red;", 30_000)}}}</style><rect id='x' width='9' height='9'/>" + Tree(4),
        ["spaces"] = () => $"<path id='x' d='{Repeat(" ", 1_000_000)}M0 0h9'/>" + Tree(4),
        ["places of letters"] = () => $"<text id='x' x='{Repeat("1 ", 30_000)}'>a</text>" + Tree(4),
        ["languages"] = () => $"<rect id='x' width='9' height='9' systemLanguage='{Repeat("de,", 300_000)}'/>" + Tree(4),
        ["parts that nobody sees"] = () => $"<g id='x'>{Repeat("<title/>", 100_000)}</g>" + Tree(4),
        ["parts of a shape"] = () => $"<rect id='x' width='9' height='9'>{Repeat("<title/>", 100_000)}</rect>" + Tree(4),
        ["parts to choose from"] = () => $"<switch id='x'>{Repeat("<title/>", 100_000)}</switch>" + Tree(4),
        ["values of outer elements"] = () => Nested("<g>", 300, $"<rect id='x' width='9' height='9' opacity='inherit'/>{Tree(4)}", "</g>"),
        ["clipping paths deep in the file"] = () => Nested("<g fill='red' stroke='blue' stroke-width='2'>", 300, $"<clipPath id='c'>{Rect}</clipPath>", "</g>") + "<rect id='x' width='9' height='9' clip-path='url(#c)'/>" + Tree(4),

        // Many small things.
        ["pieces of a style sheet"] = () => $"<style>{Repeat("<![CDATA[a]]>", 700_000)}</style>" + Rect,
        ["pieces of a style sheet between elements"] = () => $"<style>{Repeat("a{}<g/>", 400_000)}</style>" + Rect,
        ["pieces of a text"] = () => $"<text>{Repeat("<![CDATA[a]]>", 700_000)}</text>",
        ["letters with space between them"] = () => $"<text letter-spacing='1'>{Repeat("ab ", 33_000)}</text>",
        ["texts with a length"] = () => $"<text>{Repeat("<tspan textLength='5'>ab</tspan>", 50_000)}</text>",
        ["lengths inside lengths"] = () => $"<text>{Nested("<tspan textLength='5' rotate='1'>", 300, Repeat("ab", 25_000), "</tspan>")}</text>",
        ["selectors that nobody knows"] = () => $"<style>{Each(1_000_000, i => $":{i:x},")}a{{fill:red}}</style>" + Rect,
        ["selectors"] = () => $"<style>{Repeat("a,", 4_000_000)}a{{fill:red}}</style>" + Rect,
        ["rules"] = () => $"<style>{Repeat("a{fill:red}", 800_000)}</style>" + Rect,
        ["classes"] = () => $"<style>{Repeat(".a.b{fill:red}", 20_000)}</style><rect class='{Repeat("c ", 1_000_000)}a' width='9' height='9'/>",
        ["rules that all apply"] = () => $"<style>{Repeat(".a{fill:red}", 60_000)}</style>{Repeat("<rect class='a' width='9' height='9'/>", 1000)}",
        ["attributes"] = () => $"<rect {Each(300_000, i => $"a{i}='' ")} width='9' height='9'/>" + Repeat(Rect, 1000),
        ["unknown colours"] = () => Each(100_000, i => $"<rect width='9' height='9' fill='c{i}'/>"),
        ["dots"] = () => $"<path stroke='red' stroke-linecap='round' d='{Repeat("M0 0z", 1_900_000)}'/>",
        ["opacities"] = () => Each(200_000, i => FormattableString.Invariant($"<path d='M0 0h9v9' opacity='{0.1 + i / 1e6}'/>")),
        ["two opacities"] = () => Each(100_000, i => FormattableString.Invariant($"<path d='M0 0h9v9' stroke='red' fill-opacity='{0.1 + i % 317 / 1e3}' stroke-opacity='{0.1 + i / 317 / 1e3}'/>")),
        ["clipping paths with several shapes"] = () => $"<clipPath id='c'><circle r='70'/><circle r='60'/></clipPath>{Repeat("<rect clip-path='url(#c)' width='99' height='99'/>", 80_000)}",
        ["groups"] = () => $"<g id='x' opacity='.5'>{Rect}{Rect}</g>" + Tree(5),

        // Pictures inside the picture.
        ["pictures that repeat themselves"] = () => Each(60, i => Picture($"<path id='x' d='M0 0h9v{i}z' fill='red'/>" + Tree(5))),
        ["pictures with a long text"] = () => Each(50, i => Picture($"<!--{i}{Repeat(" ", 9_000_000)}-->" + Rect)),
        ["pictures with entities"] = () => Each(1000, i => Image("image/svg+xml", Zip(Encoding.UTF8.GetBytes($"<!DOCTYPE svg [<!ENTITY a '{Repeat("a", 9000)}'>]>{Start}<text y='{i}'>{Repeat("&a;", 100)}</text></svg>")))),
        ["the same picture"] = () => $"<image id='x' width='9' height='9' href='data:image/png;base64,{Convert.ToBase64String(EmptyPng(1000, 0))}{Repeat(" ", 2_000_000)}'/>" + Tree(4),
        ["large images"] = () => Each(300, i => Image("image/png", EmptyPng(7000, i))),
        ["a large image"] = () => Image("image/png", EmptyPng(7000, 0)).Replace("<image", "<image id='x'", StringComparison.Ordinal) + Tree(4),
    };

    public static TheoryData<string> Names => [.. Files.Keys];

    [Theory]
    [MemberData(nameof(Names))]
    public void Small_files_cannot_cause_much_work(string name)
    {
        var file = Zip(Encoding.UTF8.GetBytes(Start + Files[name]() + End));
        Limits.Check(() =>
        {
            try
            {
                var image = ImageSource.FromBytes(file, "logo.svg");
                var document = Pdf.Create(doc => doc.Title("SVG").Culture("en-GB").Image(image, "a"));
                document.Save(Stream.Null);
                Assert.InRange(document.Warnings.Count, 0, 60);
            }
            catch (ImageException e)
            {
                Assert.StartsWith("'logo.svg': ", e.Message, StringComparison.Ordinal);
                TestContext.Current.TestOutputHelper?.WriteLine(e.Message);
            }
        });
    }

    /// <summary>A program can load its logo when it starts, with a large stack, and use it later in a small thread.</summary>
    [Fact]
    public void Pictures_can_be_saved_with_less_stack_than_they_were_loaded_with()
    {
        var deep = "<clipPath id='c'><rect width='9' height='9'/><circle r='9'/></clipPath>" + Nested("<g opacity='.5' clip-path='url(#c)'>", 900, "{0}", "</g>");
        var content = deep.Replace("{0}", Rect + Rect, StringComparison.Ordinal);
        for (var i = 0; i < 3; i++) content = deep.Replace("{0}", Picture(content) + Rect, StringComparison.Ordinal);
        AssertUsable(content);
        // The most that is allowed.
        for (var depth = 1; depth <= 128; depth *= 2) AssertUsable(deep.Replace("{0}", Rect + Rect, StringComparison.Ordinal).Replace(Repeat("<g opacity='.5' clip-path='url(#c)'>", 900), Repeat("<g opacity='.5' clip-path='url(#c)'>", depth), StringComparison.Ordinal).Replace(Repeat("</g>", 900), Repeat("</g>", depth), StringComparison.Ordinal));

        static void AssertUsable(string content)
        {
            ImageSource? image = null;
            var refused = Limits.OnStack(64 * 1024 * 1024, () => image = ImageSource.FromBytes(Encoding.UTF8.GetBytes(Start + content + End)));
            if (refused is not null) Assert.IsType<ImageException>(refused.SourceException);
            else Assert.Null(Limits.OnStack(256 * 1024, () => Pdf.Create(doc => doc.Title("SVG").Culture("en-GB").Image(image!, "a")).Save(Stream.Null)));
        }
    }

    /// <summary>Without this, a file of 1.7 KB made a PDF that readers never finish to draw.</summary>
    [Fact]
    public void Repetitions_in_pictures_inside_pictures_multiply()
    {
        var content = Rect;
        for (var i = 0; i < 3; i++) content = Picture(content).Replace("<image", "<image id='x'", StringComparison.Ordinal) + Tree(4);
        Assert.Contains("250,000", Assert.Throws<ImageException>(() => ImageSource.FromBytes(Encoding.UTF8.GetBytes(Start + content + End))).Message);
    }

    /// <summary>Files of real programs with values that belong somewhere else, or that no program would write. They cause an <see cref="ImageException"/> or nothing.</summary>
    [Fact]
    public void Wrong_values_never_cause_other_errors()
    {
        string[] strange = ["1e300", "-1e300", "1e-300", "1e308", "99999999999", "1e17", "0", "-0", "-1", "NaN", "", " ", ",", "100%", "1em", "inherit", "none", "url(#none)", "\uD83D\uDE00", "e\u0301", "\u200B", "\u0627"];
        var files = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "svg"), "*.svg").Order(StringComparer.Ordinal).Select(File.ReadAllText).ToList();
        Assert.True(files.Count > 5, "The files are missing.");
        var values = files.SelectMany(f => Values().Matches(f)).Select(m => m.Value).Distinct().ToList();
        var random = new Random(1);
        var (pictures, refused) = (0, 0);
        for (var i = 0; i < 600; i++)
        {
            var file = files[random.Next(files.Count)];
            for (var changes = random.Next(1, 5); changes > 0; changes--)
            {
                var places = Values().Matches(file).Where(m => !m.Value.StartsWith("http://www.w3.org", StringComparison.Ordinal)).ToList();
                var place = places[random.Next(places.Count)];
                var numbers = Numbers().Matches(place.Value);
                var next = random.Next(3) switch
                {
                    0 when numbers.Count > 0 => numbers[random.Next(numbers.Count)] is var n ? place.Value[..n.Index] + strange[random.Next(strange.Length)] + place.Value[(n.Index + n.Length)..] : "",
                    1 => strange[random.Next(strange.Length)],
                    _ => values[random.Next(values.Count)],
                };
                file = file[..place.Index] + next + file[(place.Index + place.Length)..];
            }
            try
            {
                var image = ImageSource.FromBytes(Encoding.UTF8.GetBytes(file));
                Pdf.Create(doc => doc.Title("SVG").Culture("en-GB").ReplaceMissingCharacters().Image(image, "a")).Save(Stream.Null);
                pictures++;
            }
            catch (ImageException) { refused++; }
        }
        Assert.True(pictures > 300 && refused > 5, $"{pictures} pictures, {refused} errors.");
    }

    /// <summary>What is between the quotes of an attribute.</summary>
    [GeneratedRegex("""(?<=[\w:-]=['"])[^'"<>]*(?=['"])""")]
    private static partial Regex Values();

    /// <summary>The guide says how much memory an image needs. A second copy of all pixels would double it.</summary>
    [Fact]
    public void Saving_a_large_image_does_not_copy_its_pixels()
    {
        const int size = 4000;
        var image = ImageSource.FromBytes(EmptyPng(size, 7));
        var document = Pdf.Create(doc => doc.Title("Image").Culture("en-GB").Image(image, "a"));
        Limits.Check(() => document.Save(Stream.Null), megabytes: size * size / 2 / 1e6);
    }

    [GeneratedRegex(@"-?[0-9.]+(e-?[0-9]+)?")]
    private static partial Regex Numbers();

    private static string Repeat(string text, int count) => new StringBuilder(text.Length * count).Insert(0, text, count).ToString();

    private static string Each(int count, Func<int, string> content) => string.Concat(Enumerable.Range(0, count).Select(content));

    private static string Nested(string start, int count, string content, string end) => Repeat(start, count) + content + Repeat(end, count);

    /// <summary>Shows the element "x" ten times, or a hundred times for two levels, and so on.</summary>
    private static string Tree(int levels) =>
        $"<defs>{Each(levels, i => $"<g id='t{i + 1}'>{Repeat(i == 0 ? "<use href='#x'/>" : $"<use href='#t{i}'/>", 10)}</g>")}</defs><use href='#t{levels}'/>";

    private static string Gradient(int colors, double opacity) =>
        $"<linearGradient id='g'>{Each(colors, i => FormattableString.Invariant($"<stop offset='{(double)i / colors:0.#####}' stop-color='red' stop-opacity='{(i % 2 == 0 ? 1 : opacity)}'/>"))}</linearGradient>";

    private static string Picture(string content) => Image("image/svg+xml", Zip(Encoding.UTF8.GetBytes(Start + content + End)));

    private static string Image(string type, byte[] data) => $"<image width='9' height='9' href='data:{type};base64,{Convert.ToBase64String(data)}'/>";

    private static byte[] Zip(byte[] content)
    {
        var result = new MemoryStream();
        using (var gzip = new GZipStream(result, CompressionLevel.Optimal)) gzip.Write(content);
        return result.ToArray();
    }

    /// <summary>A white image that takes 8 KB for 49 million pixels.</summary>
    private static byte[] EmptyPng(int size, int gray)
    {
        var file = new MemoryStream();
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, size);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), size);
        header[8] = 1;
        Chunk("IHDR", header);
        var pixels = new MemoryStream();
        using (var zlib = new ZLibStream(pixels, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            var row = new byte[1 + (size + 7) / 8];
            row[1] = (byte)gray;
            for (var i = 0; i < size; i++) zlib.Write(row);
        }
        Chunk("IDAT", pixels.ToArray());
        Chunk("IEND", []);
        return file.ToArray();

        void Chunk(string type, byte[] data)
        {
            var content = new byte[data.Length + 12];
            BinaryPrimitives.WriteInt32BigEndian(content, data.Length);
            Encoding.ASCII.GetBytes(type, content.AsSpan(4));
            data.CopyTo(content, 8);
            BinaryPrimitives.WriteUInt32BigEndian(content.AsSpan(8 + data.Length), Crc(content.AsSpan(4, 4 + data.Length)));
            file.Write(content);
        }

        static uint Crc(ReadOnlySpan<byte> data)
        {
            var sum = uint.MaxValue;
            foreach (var b in data)
            {
                sum ^= b;
                for (var i = 0; i < 8; i++) sum = (sum & 1) != 0 ? 0xEDB88320 ^ sum >> 1 : sum >> 1;
            }
            return ~sum;
        }
    }
}

[CollectionDefinition(nameof(HostileSvgTests), DisableParallelization = true)]
public class HostileSvgCollection;
