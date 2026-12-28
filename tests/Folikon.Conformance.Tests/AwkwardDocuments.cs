using Folikon.Core.Documents;
using Folikon.Core.Fonts;
using Folikon.Core.Images;
using Folikon.Core.Tests.Images;
using Folikon.Core.Text;
using Folikon.Layout;
using Folikon.Layout.Blocks;
using Folikon.Layout.Columns;
using Folikon.Layout.Pages;
using Folikon.Layout.Tests.Paging;
using Folikon.Layout.Text;
using Folikon.Tests.Shared;

namespace Folikon.Conformance.Tests;

/// <summary>Documents that are unusual but allowed. They must conform just like ordinary ones.</summary>
internal static class AwkwardDocuments
{
    public static IReadOnlyDictionary<string, Action<Stream>> All { get; } = new SortedDictionary<string, Action<Stream>>(StringComparer.Ordinal)
    {
        ["attachments"] = s => Pdf.Create(doc =>
        {
            doc.Title("Attachments").Culture("en-GB").Created(new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero)).Paragraph("Two files");
            doc.Attach(new Attachment("data.xml", "<a>ä</a>"u8.ToArray(), "text/xml", "Data") { Relationship = AttachmentRelationship.Data });
            doc.Attach(new Attachment("Überblick & mehr.txt", [], "text/plain", "Empty – but there"));
            doc.Metadata(new("Example <schema>", "urn:example#", "ex", [new("Kind", "A & B", "What it is"), new("Empty", "", "Nothing")]));
        }).Save(s),
        ["backgrounds-and-sections"] = s => Pdf.Create(doc =>
        {
            var cover = ImageSource.FromFile(Path.Combine(AppContext.BaseDirectory, "svg", "illustrator.svg"));
            doc.Title("Backgrounds").Culture("en-GB").Created(new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero)).Background(ImageSource.FromBytes(TestImages.Png("basn6a16"))).FirstPageBackground(cover).Footer(f => f.PageNumbers("{0}/{1}"));
            doc.TableOfContents();
            doc.Section(p => { p.Page(PageSize.A4.Landscape()).Background(null); p.Heading("Wide"); p.List(l => l.Item("a")); });
            doc.Section(_ => { });
            doc.Heading("End");
        }).Save(s),
        ["composed-letters"] = s => Write(s, ComposedLetters.Load(('é', 'e', '´', 101, 0), ('ñ', 'n', '˜', 101, 0)), (StructureType.Paragraph, "Café Núñez, señor")),
        ["contents"] = s => Pdf.Create(doc =>
        {
            doc.Title("Contents").Culture("en-GB").Created(new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero)).Footer(f => f.PageNumbers("{0}/{1}"));
            doc.Heading("Contents");
            doc.TableOfContents();
            doc.PageBreak();
            for (var i = 0; i < 80; i++)
            {
                doc.Heading($"Größe {i}", i % 3 + 1);
                doc.Paragraph(string.Join(" ", Enumerable.Repeat("Text", 100)));
            }
        }).Save(s),
        ["empty-table"] = Table(0, hasTotal: false),
        ["empty-table-with-total"] = Table(0, hasTotal: true),
        ["header-rows-only"] = s => WriteFreeTable(s, t => t.HeaderRow(r => r.Cell("Header"))),
        ["total-rows-only"] = s => WriteFreeTable(s, t => t.TotalRow(r => { r.Cell("Total"); r.Cell("5"); })),
        ["headings-in-cells"] = s => WriteFreeTable(s, t => { t.HeaderRow(r => r.Cell("Header")); t.Row(r => r.Cell(c => c.Heading("Inside", 2))); }),
        ["empty-page"] = s => Write(s, DefaultFonts.Regular),
        ["heading-levels"] = s => Write(s, DefaultFonts.Regular, [.. "1231233456121".Select(level => (StructureType.Heading1 + (level - '1'), $"Level {level}"))]),
        ["images"] = WriteImages,
        ["later-totals"] = s => Pdf.Create(doc =>
        {
            // The number of pages is filled in at the end, together with a picture that is partly transparent.
            var logo = ImageSource.FromBytes(System.Text.Encoding.UTF8.GetBytes("<svg viewBox='0 0 40 10' xmlns='http://www.w3.org/2000/svg'><g opacity='.5'><rect width='30' height='8'/><circle r='9' fill='red'/></g><text y='9' font-size='9'>Logo</text></svg>"));
            doc.Title("Totals").Culture("en-GB").Created(new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero));
            doc.FirstPageHeader(h => h.Paragraph("Cover")).Header(h => h.Row(r => { r.Item(c => c.DecorativeImage(logo).Width(40.Pt)); r.Item(c => c.PageNumbers("{0} of {1}").AlignRight()); })).Footer(f => { f.Line(); f.PageNumbers("Page {0} of {1}").AlignCenter(); });
            for (var i = 0; i < 60; i++) { doc.Paragraph($"Page {i}"); doc.PageBreak(); }
            doc.Section(p => { p.Page(PageSize.A5.Landscape()).Footer(f => f.Table([1], t => t.Column("Total", _ => "x"))); for (var i = 0; i < 20; i++) { p.Paragraph($"{i}"); p.PageBreak(); } });
            doc.Section(p => { p.Header(h => h.PageNumbers("{1}")); for (var i = 0; i < 20; i++) { p.Paragraph($"{i}"); p.PageBreak(); } });
        }).Save(s),
        ["languages"] = WriteLanguages,
        ["links-and-lists"] = WriteLinksAndLists,
        ["links-in-text"] = s => Pdf.Create(doc =>
        {
            doc.Title("Links").Culture("en-GB").Created(new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero)).Footer(f => f.Paragraph("Not a link").Link("https://example.org/"));
            doc.Heading("Links").Anchor("top").LinkTo("end");
            doc.Table(t => t.Row(r => { r.Cell(c => c.Paragraph(p => p.Text("See ").Text(new string('x', 400)).Link("https://example.org/münchen", "Größe"))).RowHeader(); r.Cell("b"); }));
            doc.Paragraph(p => p.Text("Zum ").Language("de").Link("mailto:a@example.org").Text("office").Link("mailto:a@example.org").Text(" ").Text("  ").LinkTo("top").Text("."));
            doc.PageBreak();
            doc.List(l => l.Item(i => i.Paragraph("Last").Anchor("end").LinkTo("top")));
        }).Save(s),
        ["long-table"] = WriteLongTable,
        ["no-heading"] = s => Write(s, DefaultFonts.Regular, (StructureType.Paragraph, "Text")),
        ["row-headers"] = s => WriteBlock(s, 300, 200, new TableBlock([new ColumnWidth.Content(), new ColumnWidth.Share(1)], [],
            new RowList([.. new[] { ("Net", "100"), ("VAT", ""), ("Total", "119") }.Select(r => new TableRow([TextCell(r.Item1, HeaderScope.Row), TextCell(r.Item2)]))]), [], new TableStyle())),
        ["substituted-characters"] = s => Write(s, DefaultFonts.Regular,
            (StructureType.Paragraph, "Icon \uE000 end"), (StructureType.Paragraph, "Never a character: \uFFFE \uFDD0 \U0001FFFF"),
            (StructureType.Paragraph, "Invisible \u3164 end"), (StructureType.Paragraph, "Other scripts: 漢字 \U000F0000 عميل \uE000")),
        ["table"] = WriteTable,
        ["vector-pictures"] = WritePictures,
    };

    private static void WritePictures(Stream stream) => Pdf.Create(doc =>
    {
        doc.Title("Pictures").Culture("en-GB").Created(new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero));
        foreach (var (i, content) in new[]
        {
            "", "<rect width='50' height='50' fill='red'/>", "<g opacity='.5'><rect width='50' height='50' stroke='red' stroke-opacity='.3'/><circle r='30' opacity='.2'/></g>",
            // Numbers that need more than 32 bits.
            "<radialGradient id='h' gradientUnits='userSpaceOnUse' cx='1e200' cy='4' r='1e60'><stop stop-color='red'/><stop offset='1' stop-opacity='.1'/></radialGradient><rect width='9' height='9' fill='url(#h)'/>",
            "<text font-size='1' y='5' letter-spacing='1e8' word-spacing='-1e30'>a b c</text><text x='1e12' y='-1e12' dx='1e30' stroke='red' stroke-width='1e200'>a<tspan x='5'>b</tspan></text>",
            "<path d='M1e14 1e14l1e14 9' stroke='red' transform='scale(2 1)'/><path d='M1e12 1e12h-1e12' transform='translate(-1e12 -1e12)' stroke='red' stroke-width='1e10'/>",
            string.Concat(Enumerable.Repeat("<svg x='1'>", 60)) + "<rect width='50' height='50'/>" + string.Concat(Enumerable.Repeat("</svg>", 60)),
            "<path d='M0 0h50' stroke='red' stroke-dasharray='3 4' transform='scale(1 3)' stroke-width='3'/>",
            "<linearGradient id='a'><stop stop-color='red'/><stop offset='.5'/><stop offset='1' stop-color='blue'/></linearGradient><radialGradient id='b'><stop stop-opacity='0'/><stop offset='1'/></radialGradient><rect width='90' height='90' fill='url(#b)' stroke='url(#a)' stroke-width='9'/>",
            "<clipPath id='c'><circle cx='30' cy='30' r='30'/><circle cx='50' cy='50' r='30'/></clipPath><g clip-path='url(#c)' opacity='.7'><rect width='90' height='90'/><rect width='50' height='50' fill='red'/></g>",
            "<linearGradient id='d'><stop stop-color='red'/><stop offset='1' stop-opacity='.1'/></linearGradient><clipPath id='e'><text y='50' font-size='40'>Clip</text></clipPath><rect width='90' height='90' clip-path='url(#e)'/><text y='90' font-size='30' fill='url(#d)' stroke='red' opacity='.8'>Größe</text>",
            $"<image width='50' height='50' opacity='.5' href='data:image/png;base64,{Convert.ToBase64String(TestImages.Png("basn6a16"))}'/><image x='50' width='50' height='50' href='data:image/svg+xml,%3Csvg viewBox=%220 0 5 5%22%3E%3Ccircle r=%225%22 opacity=%22.5%22/%3E%3C/svg%3E'/>",
        }.Index())
        {
            doc.Image(ImageSource.FromBytes(System.Text.Encoding.UTF8.GetBytes($"<svg viewBox='0 0 100 100' xmlns='http://www.w3.org/2000/svg'>{content}</svg>")), $"Picture {i}");
        }
        foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "svg"), "*.svg").Order(StringComparer.Ordinal)) doc.Image(ImageSource.FromFile(file), Path.GetFileName(file)).Width(300);
    }).Save(stream);

    /// <summary>With cells over several columns and rows, empty cells, totals, and a row that is taller than a page.</summary>
    private static void WriteLongTable(Stream stream)
    {
        var rows = new List<TableRow>();
        for (var i = 0; i < 12; i++)
        {
            rows.Add(new([TextCell($"Group {i}") with { RowSpan = 2 }, TextCell("First"), TextCell("")]));
            rows.Add(new([TextCell(i == 5 ? string.Join(" ", Enumerable.Repeat("A very long description.", 60)) : "Second"), TextCell($"{i}")]));
            rows.Add(new([TextCell("Over all columns") with { ColumnSpan = 3 }]));
        }
        WriteBlock(stream, 300, 200, new TableBlock([new ColumnWidth.Fixed(80), new ColumnWidth.Share(1), new ColumnWidth.Content()],
            [new([TextCell("Group", HeaderScope.Column), TextCell("Item", HeaderScope.Column), TextCell("Count", HeaderScope.Column)])], new RowList(rows),
            [new([TextCell("Total", HeaderScope.Row) with { ColumnSpan = 2 }, TextCell("66")])],
            new TableStyle { CellPadding = new(3), HeaderBackground = new(230, 230, 230), HeaderLine = 1, RowLine = 0.5, HeaderLineColor = new(100, 100, 100), RowLineColor = new(100, 100, 100) }));
    }

    private static TableCell TextCell(string text, HeaderScope? header = null) =>
        new(new ParagraphBlock([new TextInline(text, new TextStyle(Layout.Text.FontFamily.BuiltIn, 10, default, "en"))], HorizontalAlignment.Left), Header: header);

    private static void WriteBlock(Stream stream, double width, double height, Block block)
    {
        var document = new DocumentWriter(stream, SampleDocuments.Properties("Awkward", "en"));
        block.AddStructure(document.Root);
        var context = new LayoutContext([], MissingCharacterPolicy.Fail, _ => { });
        for (Block? rest = block; rest is not null;)
        {
            var placement = rest.Place(new(width - 40, height - 40, IsFresh: true), context);
            placement.Part!.Draw(document.BeginPage(width, height), 20, 20);
            rest = placement.Rest;
        }
        document.Finish();
    }

    /// <summary>Documents from random blocks. Those that cannot be laid out on their page are left out.</summary>
    public static IEnumerable<KeyValuePair<string, Action<Stream>>> Random(int count)
    {
        for (var seed = 1; seed <= count; seed++)
        {
            var random = new RandomDocument(seed);
            var (sections, stream) = (random.Sections(), new MemoryStream());
            try { new DocumentLayout(sections, new LayoutContext([], MissingCharacterPolicy.Fail, _ => { })).Write(new DocumentWriter(stream, SampleDocuments.Properties("Random", "en"))); }
            catch (DocumentException) { continue; }
            yield return new($"random-{seed}", s => s.Write(stream.ToArray()));
        }
    }

    private static Action<Stream> Table(int rows, bool hasTotal) => s => Pdf.Create(doc =>
    {
        doc.Title("Table").Culture("en-GB").Created(new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero));
        doc.Table(Enumerable.Range(0, rows), t =>
        {
            t.Column("Number", x => x);
            t.Column("Name", x => $"Item {x}");
            if (hasTotal) t.Total("Total", rows);
        });
    }).Save(s);

    private static void WriteFreeTable(Stream stream, Action<FreeTableBuilder> build) => Pdf.Create(doc =>
    {
        doc.Title("Table").Culture("en-GB").Created(new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero));
        doc.Heading("Table");
        doc.Table(build);
    }).Save(stream);

    private static void WriteImages(Stream stream)
    {
        var photo = ImageRenderingTests.FourColors();
        var profile = Core.Resources.Read("sRGB-v2-magic.icc");
        byte[][] files =
        [
            photo, [.. photo[..2], .. TestImages.Orientation(6, isLittleEndian: true), .. photo[2..]],
            TestImages.Png("basn0g08"), TestImages.Png("basn4a08"), TestImages.Png("basn6a16"), TestImages.Png("tbbn3p08"),
            TestImages.BuildPng(1, 1, 6, [0, 9, 9, 9, 100], ("iCCP", [.. "Name\0\0"u8, .. TestImages.Compress(profile)])),
        ];
        var document = new DocumentWriter(stream, SampleDocuments.Properties("Images", "en"));
        var page = document.BeginPage(400, 300);
        foreach (var (i, file) in files.Index())
        {
            var figure = document.Root.AddChild(StructureType.Figure);
            figure.Description = $"Picture {i}";
            page.DrawImage(figure, RasterImage.Load(file), 20 + 50 * i, 20, 40, 40);
        }
        page.Decoration = DecorationKind.Header;
        page.DrawImage(null, RasterImage.Load(photo), 20, 200, 40, 40);
        document.Finish();
    }

    /// <summary>Both kinds of links, one over two lines, lists inside lists, contents, and bookmarks in three levels, on three pages.</summary>
    private static void WriteLinksAndLists(Stream stream)
    {
        var document = new DocumentWriter(stream, SampleDocuments.Properties("Links and lists", "en"));
        var page = document.BeginPage(400, 300);
        var contents = document.Root.AddChild(StructureType.Contents);
        foreach (var (i, title) in new[] { "Lists", "Größe" }.Index())
        {
            var link = contents.AddChild(StructureType.ContentsItem).AddChild(StructureType.Reference).AddChild(StructureType.Link);
            DrawAt(page, link, 20, 40 + 20 * i, title);
            page.DrawDecorationText(100, 40 + 20 * i, 10, default, SampleDocuments.Shape(DefaultFonts.Regular, ". . . . .", "en")[0]);
            DrawAt(page, link, 200, 40 + 20 * i, $"{i + 2}");
            page.AddLink(link, new LinkTarget.Place(title), $"{title}, page {i + 2}", 20, 30 + 20 * i, 200, 14);
        }
        page.AddDestination("Contents", 30);

        page = document.BeginPage(400, 300);
        DrawAt(page, document.Root.AddChild(StructureType.Heading1), 20, 40, "Lists");
        page.AddDestination("Lists", 30);
        var (outer, y) = (document.Root.AddChild(StructureType.List), 60.0);
        outer.Numbering = ListNumbering.Decimal;
        for (var i = 1; i <= 2; i++)
        {
            var body = Item(outer, 20, $"{i}.", $"Item {i}");
            var inner = body.AddChild(StructureType.List);
            inner.Numbering = ListNumbering.Disc;
            foreach (var text in new[] { "First", "", "Third" }) Item(inner, 40, "•", text);
        }

        page = document.BeginPage(400, 300);
        DrawAt(page, document.Root.AddChild(StructureType.Heading1), 20, 40, "Größe");
        page.AddDestination("Größe", 30);
        var paragraph = document.Root.AddChild(StructureType.Paragraph);
        DrawAt(page, paragraph, 20, 60, "The source is ");
        var web = paragraph.AddChild(StructureType.Link);
        DrawAt(page, web, 300, 60, "the office ");
        DrawAt(page, web, 20, 75, "of statistics");
        foreach (var (x, top, width) in new[] { (300, 50, 60), (20, 65, 70) })
            page.AddLink(web, new LinkTarget.Web("https://www.example.org/münchen?a=1&b=(2)"), "To the office of statistics", x, top, width, 12);
        DrawAt(page, paragraph, 100, 75, ". ");
        document.SetOutline([new("Contents", 1, "Contents"), new("Lists", 1, "Lists"), new("Größe", 2, "Größe"), new("Deeper", 3, "Größe"), new("Last", 1, "Größe")], isOpen: true);
        document.Finish();

        StructureElement Item(StructureElement list, double x, string label, string text)
        {
            var item = list.AddChild(StructureType.ListItem);
            DrawAt(page, item.AddChild(StructureType.Label), x, y, label);
            var body = item.AddChild(StructureType.ListBody);
            if (text.Length > 0) DrawAt(page, body.AddChild(StructureType.Paragraph), x + 20, y, text);
            y += 15;
            return body;
        }
    }

    private static void WriteLanguages(Stream stream)
    {
        var document = new DocumentWriter(stream, SampleDocuments.Properties("Languages", "en"));
        var page = document.BeginPage(400, 200);
        var paragraph = document.Root.AddChild(StructureType.Paragraph);
        var quote = paragraph.AddChild(StructureType.Span);
        quote.Language = "fr-FR";
        DrawAt(page, quote, 20, 40, "Bonjour ");
        DrawAt(page, paragraph, 80, 40, "means good day.");
        document.Finish();
    }

    private static void WriteTable(Stream stream)
    {
        var document = new DocumentWriter(stream, SampleDocuments.Properties("Table", "en"));
        var page = document.BeginPage(400, 300);
        page.Decoration = DecorationKind.Header;
        page.DrawDecorationText(20, 15, 8, default, SampleDocuments.Shape(DefaultFonts.Regular, "Header", "en")[0]);
        var table = document.Root.AddChild(StructureType.Group).AddChild(StructureType.Table);
        Row(StructureType.TableHead, 40, ("Item", 1, 1, true), ("Size", 1, 1, true), ("Price", 1, 1, true));
        Row(StructureType.TableBody, 60, ("Bolt", 1, 2, true), ("", 1, 1, false), ("5", 1, 1, false));
        Row(StructureType.TableBody, 80, ("M8", 1, 1, false), ("6", 1, 1, false));
        Row(StructureType.TableBody, 100, ("", 1, 1, false), ("", 1, 1, false), ("", 1, 1, false));
        Row(StructureType.TableFoot, 120, ("Total", 2, 1, true), ("11", 1, 1, false));
        document.Finish();

        void Row(StructureType section, double y, params (string Text, int Columns, int Rows, bool IsHeader)[] cells)
        {
            var row = table.AddChild(section).AddChild(StructureType.TableRow);
            foreach (var (i, cell) in cells.Index())
            {
                var element = row.AddChild(cell.IsHeader ? StructureType.HeaderCell : StructureType.Cell);
                (element.ColumnSpan, element.RowSpan) = (cell.Columns, cell.Rows);
                element.Scope = section == StructureType.TableHead ? HeaderScope.Column : HeaderScope.Row;
                if (cell.Text.Length > 0) DrawAt(page, element.AddChild(StructureType.Paragraph), 20 + 100 * i, y, cell.Text);
            }
        }
    }

    private static void DrawAt(PageCanvas page, StructureElement element, double x, double y, string text) =>
        page.DrawText(element, x, y, 10, default, SampleDocuments.Shape(DefaultFonts.Regular, text, "en")[0]);

    private static void Write(Stream stream, FontFace font, params (StructureType Type, string Text)[] lines)
    {
        var document = new DocumentWriter(stream, SampleDocuments.Properties("Awkward", "en"));
        var page = document.BeginPage(SampleDocuments.PageWidth, SampleDocuments.PageHeight);
        var preparer = new TextPreparer(new OpenTypeShaper(), new(font), MissingCharacterPolicy.Substitute, _ => { });
        foreach (var (i, (type, text)) in lines.Index())
        {
            var (element, x) = (document.Root.AddChild(type), SampleDocuments.Margin);
            foreach (var run in preparer.Prepare(text, "en"))
            {
                page.DrawText(element, x, 100 + 20 * i, 12, new(0, 0, 0), run);
                x += SampleDocuments.WidthOf(run, 12);
            }
        }
        document.Finish();
    }
}
