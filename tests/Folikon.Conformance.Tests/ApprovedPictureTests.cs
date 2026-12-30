using Folikon.EInvoice;
using Folikon.Samples;
using Folikon.Samples.Guide;
using PDFtoImage;
using SkiaSharp;

namespace Folikon.Conformance.Tests;

/// <summary>
/// Compares invoices with pictures that a person has looked at and approved. After an intended change, run the
/// tests with FOLIKON_APPROVE=1, look at every changed picture, and commit it.
/// </summary>
public class ApprovedPictureTests
{
    private const int Dpi = 108, MaxDifference = 40;

    // A digit has about 40 dark pixels. Counting only over the whole page would hide such a small mistake.
    private const int TileSize = 10, MaxDifferentInFourTiles = 10;
    private const double MaxDifferentShare = 0.002;

    [Theory, InlineData("de", 5, 1), InlineData("de", 60, 4), InlineData("fr", 300, 2)]
    public void Pages_look_as_approved(string language, int lines, int pages)
    {
        var pdf = (language == "de" ? InvoiceSample.German(lines) : InvoiceSample.French(lines)).ToArray();
        if (language == "de") Assert.Equal(pages, Conversion.GetPageCount(pdf));
        var problems = Enumerable.Range(0, pages).Select(page =>
        {
            using var actual = Conversion.ToImage(pdf, page, options: new RenderOptions(Dpi: Dpi));
            return Compare(actual, $"invoice-{language}-{lines}-page-{page + 1}");
        }).Where(p => p is not null).ToList();
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Theory, InlineData("de", 1, new[] { 1 }), InlineData("fr", 13, new[] { 1, 13 }), InlineData("en", 1, new[] { 1 }), InlineData("debit", 1, new[] { 1 }), InlineData("card", 1, new[] { 1 }), InlineData("paid", 1, new[] { 1 })]
    public void Electronic_invoices_look_as_approved(string language, int pageCount, int[] pages)
    {
        var (invoice, accent) = language switch
        {
            "de" => (EInvoiceSamples.German(), "#1F4E79"),
            "fr" => (EInvoiceSamples.French(), "#7A1F3D"),
            "debit" => (EInvoiceSamples.DirectDebit(), "#1F4E79"),
            "card" => (EInvoiceSamples.Card(), "#1F4E79"),
            "paid" => (EInvoiceSamples.PaidByCard(), "#1F4E79"),
            _ => (EInvoiceSamples.EnglishCreditNote(), "#0B6E4F"),
        };
        var logo = language == "de" ? ImageSource.FromFile(Path.Combine(AppContext.BaseDirectory, "sample-logo.png")) : null;
        var pdf = invoice.ToPdf(new() { Logo = logo, Accent = Color.FromHex(accent), Website = "www.muster.example" }).ToArray();
        Assert.Equal(pageCount, Conversion.GetPageCount(pdf));
        var problems = pages.Select(page =>
        {
            using var actual = Conversion.ToImage(pdf, page - 1, options: new RenderOptions(Dpi: Dpi));
            return Compare(actual, $"einvoice-{language}-page-{page}");
        }).Where(p => p is not null).ToList();
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    /// <summary>The cover, the contents, a page with a chart and a landscape page of the report; German, Greek and Bulgarian of the languages.</summary>
    [Theory, InlineData("report", new[] { 1, 2, 4, 48 }), InlineData("languages", new[] { 2, 5, 6 })]
    public void Reports_look_as_approved(string sample, int[] pages)
    {
        var pdf = (sample == "report" ? ReportSample.Create() : LanguagesSample.Create()).ToArray();
        var problems = pages.Select(page =>
        {
            using var actual = Conversion.ToImage(pdf, page - 1, options: new RenderOptions(Dpi: Dpi));
            return Compare(actual, $"{sample}-page-{page}");
        }).Where(p => p is not null).ToList();
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    /// <summary>The pictures in the guide show what its code really makes. White space above and below is left out.</summary>
    [Theory, InlineData("getting-started"), InlineData("text"), InlineData("tables"), InlineData("tables-free"), InlineData("pages"), InlineData("images"), InlineData("e-invoices")]
    public void The_guide_shows_what_its_code_makes(string sample)
    {
        var pdf = GuideSamples.All[sample](TestDirectory.Create()).ToArray();
        using var page = Conversion.ToImage(pdf, 0, options: new RenderOptions(Dpi: Dpi));
        using var actual = Trim(page);
        Assert.Null(Compare(actual, $"guide-{sample}"));
    }

    /// <summary>Review focus: files as Illustrator, Inkscape, Excel, draw.io, ScottPlot and OxyPlot write them. See the README of their folder.</summary>
    [Theory, InlineData("illustrator"), InlineData("inkscape"), InlineData("excel"), InlineData("drawio"), InlineData("scottplot"), InlineData("oxyplot-line"), InlineData("oxyplot-pie")]
    public void Files_from_real_programs_look_right(string name)
    {
        var image = ImageSource.FromFile(Path.Combine(AppContext.BaseDirectory, "svg", name + ".svg"));
        var document = Pdf.Create(doc =>
        {
            doc.Title(name).Culture("de-DE").Created(new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero)).Margins(8).Page(new PageSize(image.Width * 0.75 + 16, image.Height * 0.75 + 16));
            doc.Image(image, name);
        });
        using var actual = Conversion.ToImage(document.ToArray(), 0, options: new RenderOptions(Dpi: Dpi));
        Assert.Null(Compare(actual, $"svg-{name}"));
        Assert.Empty(document.Warnings);
    }

    /// <summary>The comparison itself must notice small mistakes, such as one missing digit.</summary>
    [Fact]
    public void A_missing_digit_is_noticed()
    {
        using var one = Conversion.ToImage(InvoiceSample.German(5).ToArray(), 0, options: new RenderOptions(Dpi: Dpi));
        using var changed = one.Copy();
        Assert.True(LooksSame(one, changed, out _));

        // The number 1 of the first line is the only thing in this place.
        var erased = 0;
        for (var y = 405; y < 425; y++)
        {
            for (var x = 112; x < 126; x++)
            {
                if (one.GetPixel(x, y).Red < 128) erased++;
                changed.SetPixel(x, y, SKColors.White);
            }
        }
        Assert.InRange(erased, 10, 60);
        Assert.False(LooksSame(one, changed, out _));
    }

    private static SKBitmap Trim(SKBitmap page)
    {
        const int border = 24;
        var pixels = page.Pixels;
        var first = Array.FindIndex(pixels, p => p.Red < 250) / page.Width;
        var last = Array.FindLastIndex(pixels, p => p.Red < 250) / page.Width;
        var (top, bottom) = (Math.Max(0, first - border), Math.Min(page.Height, last + border));
        var trimmed = new SKBitmap(page.Width, bottom - top);
        trimmed.Pixels = pixels[(top * page.Width)..(bottom * page.Width)];
        return trimmed;
    }

    private static string? Compare(SKBitmap actual, string name)
    {
        if (Environment.GetEnvironmentVariable("FOLIKON_APPROVE") == "1")
        {
            Save(actual, Path.Combine(SourceFolder(), name + ".png"));
            return null;
        }
        var approvedPath = Path.Combine(AppContext.BaseDirectory, "approved", name + ".png");
        if (!File.Exists(approvedPath)) return $"There is no approved picture '{name}'. Create it with FOLIKON_APPROVE=1 and look at it.";
        using var approved = SKBitmap.Decode(approvedPath);
        var isSameSize = (approved.Width, approved.Height) == (actual.Width, actual.Height);
        bool[] different = [];
        if (isSameSize && LooksSame(approved, actual, out different)) return null;

        var folder = TestDirectory.Create();
        Save(actual, Path.Combine(folder, name + ".png"));
        if (isSameSize) Save(Mark(actual, different), Path.Combine(folder, name + "-difference.png"));
        return $"'{name}' looks different ({(isSameSize ? $"{different.Count(d => d)} pixels" : "another size")}). See {folder}.";
    }

    /// <summary>True if only a few pixels are clearly different, and not many of them are close together.</summary>
    private static bool LooksSame(SKBitmap a, SKBitmap b, out bool[] different)
    {
        SKColor[] first = a.Pixels, second = b.Pixels;
        different = new bool[first.Length];
        var count = 0;
        var tiles = new int[a.Width / TileSize + 2, a.Height / TileSize + 2];
        for (var i = 0; i < first.Length; i++)
        {
            SKColor p = first[i], q = second[i];
            if (Math.Abs(p.Red - q.Red) <= MaxDifference && Math.Abs(p.Green - q.Green) <= MaxDifference && Math.Abs(p.Blue - q.Blue) <= MaxDifference) continue;
            different[i] = true;
            count++;
            tiles[i % a.Width / TileSize, i / a.Width / TileSize]++;
        }

        // Four neighbouring tiles together, so that nothing hides on the edge between two.
        var most = 0;
        for (var x = 0; x + 1 < tiles.GetLength(0); x++)
            for (var y = 0; y + 1 < tiles.GetLength(1); y++) most = Math.Max(most, tiles[x, y] + tiles[x + 1, y] + tiles[x, y + 1] + tiles[x + 1, y + 1]);
        return count <= MaxDifferentShare * first.Length && most <= MaxDifferentInFourTiles;
    }

    /// <summary>A pale copy of the picture with all differences in red.</summary>
    private static SKBitmap Mark(SKBitmap image, bool[] different) => new(image.Width, image.Height)
    {
        Pixels = [.. image.Pixels.Zip(different, (p, isDifferent) => isDifferent ? SKColors.Red : new SKColor((byte)(192 + p.Red / 4), (byte)(192 + p.Green / 4), (byte)(192 + p.Blue / 4)))],
    };

    private static void Save(SKBitmap image, string path) => File.WriteAllBytes(path, image.Encode(SKEncodedImageFormat.Png, 100).ToArray());

    /// <summary>The folder with the approved pictures in the repository, not their copies next to the tests.</summary>
    private static string SourceFolder()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Folikon.slnx"))) folder = folder.Parent;
        return Path.Combine(folder?.FullName ?? throw new InvalidOperationException("The repository was not found."), "tests", "Folikon.Conformance.Tests", "Approved");
    }
}
