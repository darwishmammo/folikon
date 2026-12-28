using Folikon.Core.Tests;
using Folikon.Core.Tests.Images;
using UglyToad.PdfPig.Tokens;

namespace Folikon.Tests;

public class DocumentTests
{
    [Fact]
    public void Says_what_is_missing()
    {
        AssertRefused("doc.Title(", doc => doc.Culture("de-DE").Paragraph("a"));
        AssertRefused("doc.Culture(", doc => doc.Title("A").Paragraph("a"));
        AssertRefused("doc.Paragraph(", doc => doc.Title("A").Culture("de-DE"));
        AssertRefused("doc.Culture(", doc => doc.Title("A").Paragraph(doc.Format.Number(1, 2)));
        AssertRefused("DecorativeImage", doc => Start(doc).Image(ImageSource.FromBytes(Png), alt: " "));
        AssertRefused("level", doc => Start(doc).Heading("A", 7));
        AssertRefused("page break", doc => Start(doc).Box(b => b.PageBreak()));
        AssertRefused("{2}", doc => Start(doc).PageNumbers("{0} {2}"));

        static void AssertRefused(string hint, Action<DocumentBuilder> build) =>
            Assert.Contains(hint, Assert.Throws<DocumentException>(() => Pdf.Create(build).ToArray()).Message);
    }

    [Fact]
    public void Margins_must_leave_room()
    {
        var wide = Assert.Throws<DocumentException>(() => Create(doc => doc.Margins(top: 10.Mm, right: 110.Mm, bottom: 10.Mm, left: 110.Mm).Paragraph("a"))).Message;
        Assert.All(["margins", "220 mm", "210 mm"], part => Assert.Contains(part, wide));
        var high = Assert.Throws<DocumentException>(() => Create(doc => doc.Margins(top: 150.Mm, right: 10.Mm, bottom: 150.Mm, left: 10.Mm).Paragraph("a"))).Message;
        Assert.All(["margins", "300 mm", "297 mm"], part => Assert.Contains(part, high));
    }

    [Fact]
    public void Pages_have_a_possible_size()
    {
        foreach (var size in new PageSize[] { new(20_000, 100), new(100, 20_000), new(1, 100), new(double.NaN, 100) })
        {
            Assert.Contains("5 metres", Assert.Throws<DocumentException>(() => Create(doc => doc.Page(size).Margins(0).Paragraph("a"))).Message);
            Assert.Contains("5 metres", Assert.Throws<DocumentException>(() => Create(doc => doc.Section(s => s.Page(size).Margins(0).Paragraph("a")))).Message);
        }
    }

    /// <summary>Answers to answers, or parts of parts, can come from users. A stack that is full would end the whole program.</summary>
    [Fact]
    public void Things_can_be_100_levels_deep_and_not_more()
    {
        Action<ContainerBuilder, Action<ContainerBuilder>>[] kinds =
        [
            (c, inner) => c.Box(b => inner(b)), (c, inner) => c.KeepTogether(inner), (c, inner) => c.Row(r => r.Item(inner)), (c, inner) => c.List(l => l.Item(inner)),
            (c, inner) => c.Table(t => t.Row(r => r.Cell(inner).RowHeader())),
        ];
        foreach (var (i, kind) in kinds.Index())
        {
            void Nest(ContainerBuilder c, int levels)
            {
                if (levels == 0) c.Paragraph("a");
                else kind(c, inner => Nest(inner, levels - 1));
            }
            Assert.Null(Limits.OnStack(1024 * 1024, () => Pdf.Create(doc => { doc.Title("Deep").Culture("en-GB").Page(new PageSize(14_000, 14_000)); Nest(doc, 100); }).ToArray()));
            var error = Limits.OnStack(1024 * 1024, () => Pdf.Create(doc => { doc.Title("Deep").Culture("en-GB"); Nest(doc, 101); }).ToArray());
            Assert.True(error?.SourceException is DocumentException { Message: var message } && message.Contains("100", StringComparison.Ordinal), $"Kind {i}: {error?.SourceException}");
        }
    }

    [Fact]
    public void Null_arguments_are_named()
    {
        AssertNamed("title", doc => doc.Title(null!));
        AssertNamed("text", doc => doc.Heading(null!));
        AssertNamed("format", doc => doc.PageNumbers(null!));
        AssertNamed("keywords", doc => doc.Keywords(null!));
        AssertNamed("path", doc => doc.Image((string)null!, "a"));
        AssertNamed("sizes", doc => doc.Table(t => t.Columns(null!)));
        AssertNamed("code", doc => doc.Paragraph("a").Language(null!));
        AssertNamed("currency", doc => doc.Table([1], t => t.Column("A", x => x).AsMoney(null!)));
        AssertNamed("label", doc => doc.Table([1], t => t.Total(null!)));
        Create(doc => doc.Author(null).Subject(null).Paragraph("a"));

        static void AssertNamed(string name, Action<DocumentBuilder> build) =>
            Assert.Equal(name, Assert.Throws<ArgumentNullException>(() => Pdf.Create(doc => { Start(doc); build(doc); })).ParamName);
    }

    [Fact]
    public void Special_line_breaks_start_a_new_line()
    {
        var expected = Pdf.Create(doc => Start(doc).Paragraph("a\nb")).ToArray();
        Assert.All(["a\vb", "a\fb", "a\u2028b", "a\u2029b", "a\u0085b", "a\r\nb"], text => Assert.Equal(expected, Pdf.Create(doc => Start(doc).Paragraph(text)).ToArray()));
    }

    [Fact]
    public void Text_can_have_several_styles_and_languages()
    {
        using var pdf = Create(doc =>
        {
            doc.Heading("Title");
            doc.Paragraph(p => p.Text("Er sagte ").Text("bonjour").Italic().Language("fr-FR").Text(" und ").Text("ging").Bold().Size(20).Color(Color.FromHex("#C00000")).Text(null).LineBreak().Text("Ende"));
            doc.Paragraph("Right").AlignRight().Bold();
        });

        var letters = pdf.Pdf.GetPage(1).Letters;
        Assert.Contains("NotoSans-Bold", letters.First(l => l.Value == "T").FontName);
        Assert.Contains("NotoSans-Italic", letters.First(l => l.Value == "j").FontName);
        Assert.Contains("NotoSans-Bold", letters.Last(l => l.Value == "R").FontName);
        Assert.Equal(20, letters.First(l => l.FontName!.Contains("Bold") && l.Value == "n").PointSize, 1);
        Assert.Equal(["H1", "P", "P"], Children(pdf, "StructTreeRoot/K").Select(c => pdf.Name(c, "S")));
        Assert.Equal("fr-FR", pdf.Get<StringToken>(pdf.Catalog, "StructTreeRoot/K/K/1/K/1/Lang").Data);
        Assert.Equal(595.28 - 56.69, letters.Last(l => l.Value == "t").EndBaseLine.X, 1);
    }

    [Fact]
    public void Missing_data_leaves_empty_places()
    {
        using var pdf = Create(doc =>
        {
            doc.Paragraph((string?)null);
            doc.Paragraph(p => p.Text(null));
            doc.Row(r => { r.Item(i => i.Paragraph("")); r.Item(_ => { }); });
            doc.Box(_ => { });
            doc.Paragraph("a");
        });

        // Only the last paragraph is there, close to the top.
        Assert.Equal("a", pdf.Pdf.GetPage(1).Text);
        Assert.Single(Children(pdf, "StructTreeRoot/K"));
        Assert.True(pdf.Pdf.GetPage(1).Letters[0].StartBaseLine.Y > 841.89 - 56.69 - 14);
    }

    [Fact]
    public void Settings_apply_whatever_their_order()
    {
        static void Content(DocumentBuilder doc)
        {
            doc.Heading("Title");
            doc.Table([1.5m, 2m], t => t.Column("Amount", x => x).AsMoney("EUR"));
        }
        var theme = new Theme { TextSize = 12, Accent = new(1, 2, 3) };

        Assert.Equal(
            Pdf.Create(doc => { doc.Title("A").Culture("fr-FR").Theme(theme).Page(PageSize.A5.Landscape()).Margins(50).Created(Date); Content(doc); }).ToArray(),
            Pdf.Create(doc => { Content(doc); doc.Created(Date).Margins(50).Page(PageSize.A5.Landscape()).Theme(theme).Culture("fr-FR").Title("A"); }).ToArray());
    }

    [Fact]
    public void Pages_have_the_size_and_margins_that_were_set()
    {
        using var pdf = Create(doc =>
        {
            doc.Page(PageSize.A4.Landscape()).Margins(top: 10.Mm, right: 1, bottom: 1, left: 25.Mm);
            doc.Header(h => h.Paragraph("Header")).FirstPageHeader(h => h.Paragraph("First")).Footer(f => f.PageNumbers("{0}/{1}").AlignCenter());
            doc.Paragraph("a").KeepWithNext();
            doc.PageBreak();
            doc.Paragraph("b");
        });

        var (first, second) = (pdf.Pdf.GetPage(1), pdf.Pdf.GetPage(2));
        Assert.Equal((841.89, 595.28), (first.Width, first.Height));
        Assert.Equal(("Firsta1/2", "Headerb2/2"), (first.Text, second.Text));
        Assert.Equal(25.Mm.Points, first.Letters[0].StartBaseLine.X, 2);
        Assert.Equal((25.Mm.Points + 840.89) / 2, (first.Letters.First(l => l.Value == "1").StartBaseLine.X + first.Letters.Last(l => l.Value == "2").EndBaseLine.X) / 2, 1);
    }

    [Fact]
    public void Images_can_be_sized_and_aligned()
    {
        using var pdf = Create(doc =>
        {
            doc.Image(ImageSource.FromBytes(Png), "A dot").Width(40.Mm).AlignRight();
            doc.DecorativeImage(ImageSource.FromStream(new MemoryStream(Png)));
        });

        var figure = Assert.Single(Children(pdf, "StructTreeRoot/K"));
        var box = pdf.Get<ArrayToken>(figure, "A/BBox").Data.Select(n => ((NumericToken)n).Double).ToList();
        Assert.Equal((40.Mm.Points, 595.28 - 56.69), (box[2] - box[0], box[2]), new Close());

        var error = Assert.Throws<ImageException>(() => ImageSource.FromBytes("GIF89a"u8.ToArray(), "logo.gif"));
        Assert.Contains("'logo.gif'", error.Message);
    }

    [Fact]
    public void Reusable_parts_are_ordinary_methods()
    {
        static void Address(ContainerBuilder c, string name) => c.Box(b => b.Paragraph(name)).Padding(4).Border(1, Color.FromHex("#000000")).Background(new(240, 240, 240));

        using var pdf = Create(doc =>
        {
            doc.Header(h => Address(h, "Header"));
            Address(doc, "Body");
            doc.Row(r => { r.Item(50.Mm, i => Address(i, "Fixed")); r.Share(2, i => Address(i, "Wide")).AlignMiddle(); r.Fit(i => Address(i, "Fit")).AlignBottom(); r.Gap(5.Mm); });
            doc.KeepTogether(k => { k.Line(); k.Space(1.Cm); Address(k, "Kept"); });
        });

        Assert.Equal("HeaderBodyFixedWideFitKept", pdf.Pdf.GetPage(1).Text);
    }

    [Fact]
    public void Uses_the_fonts_of_the_theme()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "fonts");
        var company = FontFamily.FromFiles(Path.Combine(path, "SourceSans3-Regular.otf"));
        using var pdf = Create(doc => doc.Theme(new Theme { Font = company }).Paragraph("a"));
        Assert.Contains("SourceSans3", pdf.Pdf.GetPage(1).Letters[0].FontName);

        var message = Assert.Throws<DocumentException>(() => Create(doc => doc.Theme(new Theme { Font = company }).Heading("a"))).Message;
        Assert.Contains("bold", message);
        Assert.Contains("missing.ttf", Assert.Throws<FileNotFoundException>(() => FontFamily.FromFiles("missing.ttf")).Message);
        Assert.Contains("README.md", Assert.Throws<FontException>(() => FontFamily.FromFiles(Path.Combine(AppContext.BaseDirectory, "README.md"))).Message);
    }

    [Fact]
    public void Replaced_characters_are_reported()
    {
        Assert.Throws<MissingCharacterException>(() => Create(doc => doc.Paragraph("Kunde 漢")));

        var document = Pdf.Create(doc => Start(doc).ReplaceMissingCharacters().Paragraph("Kunde 漢"));
        Assert.Empty(document.Warnings);
        document.ToArray();
        Assert.Equal("FOL001", Assert.Single(document.Warnings).Code);
        document.ToArray();
        Assert.Single(document.Warnings);
    }

    [Fact]
    public void A_line_can_have_another_colour_and_thickness()
    {
        // Only a coloured line, so the content of the page is one filled rectangle.
        var content = Content(doc => doc.Line().Color(Color.FromHex("#FF0000")).Thickness(2).SpaceBefore(0).SpaceAfter(30));
        Assert.Contains("1 0 0 rg", content);
        Assert.Matches(@"56\.69\d* 783\.\d+ 481\.\d+ 2 re", content);

        // Space above and below moves what follows.
        double PlaceOf(Action<DocumentBuilder> line) { using var pdf = Create(doc => { doc.Paragraph("a"); line(doc); doc.Paragraph("b"); }); return pdf.Pdf.GetPage(1).Letters[^1].StartBaseLine.Y; }
        Assert.Equal(PlaceOf(doc => doc.Line()) - 12, PlaceOf(doc => doc.Line().SpaceAfter(20)), 2);

        static string Content(Action<DocumentBuilder> build)
        {
            using var pdf = Create(build);
            return System.Text.Encoding.Latin1.GetString(pdf.Pdf.GetPage(1).Operations is { } o ? Write(o) : []);
        }
        static byte[] Write(IReadOnlyList<UglyToad.PdfPig.Graphics.Operations.IGraphicsStateOperation> operations)
        {
            var stream = new MemoryStream();
            foreach (var operation in operations) operation.Write(stream);
            return stream.ToArray();
        }
    }

    [Fact]
    public void Text_without_wrapping_stays_on_one_line()
    {
        const string Reference = "B-2026 88/1 and more";
        var message = Assert.Throws<DocumentException>(() => Create(doc => doc.Row(r => { r.Item(30, c => c.Paragraph(Reference).NoWrap()); r.Item(_ => { }); }))).Message;
        Assert.Contains(Reference, message);

        using var pdf = Create(doc => doc.Row(r => { r.Fit(c => c.Paragraph("One\n" + Reference).NoWrap()); r.Item(c => c.Paragraph(string.Concat(Enumerable.Repeat("word ", 200)))); }));
        var lines = pdf.Pdf.GetPage(1).Letters.TakeWhile(l => l.Value != "w").GroupBy(l => Math.Round(l.StartBaseLine.Y, 1)).Select(g => string.Concat(g.Select(l => l.Value)).Trim());
        Assert.Equal(["One", Reference], lines);
    }

    [Fact]
    public void A_library_can_add_warnings()
    {
        var document = Pdf.Create(doc => Start(doc).Warn("X1", "text").Warn("X1", "text").Paragraph("a"));
        document.ToArray();
        document.ToArray();
        Assert.Equal(("X1", "text"), Assert.Single(document.Warnings) is var w ? (w.Code, w.Message) : default);
        Assert.All(["", " "], t => Assert.Throws<ArgumentException>(() => Pdf.Create(doc => doc.Warn(t, "text"))));
        Assert.All(["", " "], t => Assert.Throws<ArgumentException>(() => Pdf.Create(doc => doc.Warn("X1", t))));
    }

    /// <summary>As with lists and boxes, what a method returns changes what it has added.</summary>
    [Fact]
    public void Builders_can_be_changed_after_the_call()
    {
        using var pdf = Create(doc =>
        {
            doc.Table([1, 2], t => t.Column("A", x => x)).Column("B", x => 10 * x).AsMoney("EUR");
            doc.Table(t => t.HeaderRow(r => { r.Cell("Name"); r.Cell("Value"); })).Row(r => r.Cell("One")).Cell("Two").Bold();
            doc.Row(r => r.Item(c => c.Paragraph("Left"))).Item(c => c.Paragraph("Right"));
            doc.List(l => l.Item("First").Item("Second")).Item("Third");
            doc.Section(s => s.Paragraph("Wide")).Page(PageSize.A4.Landscape());
        });
        Assert.All(["10,00", "Two", "Right", "Third"], t => Assert.Contains(t, pdf.Pdf.GetPage(1).Text));
        Assert.Equal(841.89, pdf.Pdf.GetPage(2).Width, 0.01);
    }

    [Fact]
    public void The_date_is_now_unless_it_is_set()
    {
        var before = DateTimeOffset.UtcNow.AddSeconds(-2);
        using var pdf = new PdfInspector(Pdf.Create(doc => doc.Title("A").Culture("en-GB").Author("Me").Subject("It").Keywords("x", "y").Paragraph("a")).ToArray());

        var created = pdf.Pdf.Information.GetCreatedDateTimeOffset();
        Assert.InRange(created!.Value, before, DateTimeOffset.UtcNow.AddSeconds(2));
        Assert.Equal(("A", "Me", "It", "x, y"), (pdf.Pdf.Information.Title, pdf.Pdf.Information.Author, pdf.Pdf.Information.Subject, pdf.Pdf.Information.Keywords));
    }

    internal static readonly DateTimeOffset Date = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);

    private static byte[] Png => TestImages.BuildPng(2, 1, 2, [0, 255, 0, 0, 0, 0, 255]);

    internal static DocumentBuilder Start(DocumentBuilder doc) => doc.Title("Test").Culture("de-DE").Created(Date);

    internal static PdfInspector Create(Action<DocumentBuilder> build) => new(Pdf.Create(doc => { Start(doc); build(doc); }).ToArray());

    internal static IReadOnlyList<IToken> Children(PdfInspector pdf, string path) => pdf.Get<ArrayToken>(pdf.Catalog, path + "/K").Data;

    private sealed class Close : IEqualityComparer<(double, double)>
    {
        public bool Equals((double, double) a, (double, double) b) => Math.Abs(a.Item1 - b.Item1) < 0.01 && Math.Abs(a.Item2 - b.Item2) < 0.01;
        public int GetHashCode((double, double) obj) => 0;
    }
}
