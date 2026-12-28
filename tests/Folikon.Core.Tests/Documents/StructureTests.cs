using Folikon.Core.Documents;
using Folikon.Core.Fonts;
using Folikon.Core.Text;
using Folikon.Tests.Shared;
using UglyToad.PdfPig.Tokens;

namespace Folikon.Core.Tests.Documents;

public class StructureTests
{
    [Fact]
    public void Table_cells_state_their_scope_and_spans()
    {
        using var pdf = Write((document, page) =>
        {
            var table = document.Root.AddChild(StructureType.Table);
            var header = table.AddChild(StructureType.TableHead).AddChild(StructureType.TableRow);
            Draw(page, header.AddChild(StructureType.HeaderCell), "Item");
            Draw(page, header.AddChild(StructureType.HeaderCell), "Price");
            var row = table.AddChild(StructureType.TableBody).AddChild(StructureType.TableRow);
            var rowHeader = row.AddChild(StructureType.HeaderCell);
            (rowHeader.Scope, rowHeader.RowSpan) = (HeaderScope.Row, 3);
            Draw(page, rowHeader, "Bolt");
            Draw(page, row.AddChild(StructureType.Cell), "5");
            var total = table.AddChild(StructureType.TableFoot).AddChild(StructureType.TableRow).AddChild(StructureType.Cell);
            total.ColumnSpan = 2;
            Draw(page, total, "5");
        });

        var table = Single(pdf, pdf.Get(pdf.Catalog, "StructTreeRoot/K"));
        Assert.Equal("Table", pdf.Name(table, "S"));
        Assert.Equal(["THead", "TBody", "TFoot"], Children(pdf, table).Select(c => pdf.Name(c, "S")));
        Assert.Equal(["TR", "TR", "TR"], Children(pdf, table).Select(c => pdf.Name(Single(pdf, c), "S")));
        var cells = Children(pdf, table).SelectMany(section => Children(pdf, Single(pdf, section))).ToList();
        Assert.Equal(["TH", "TH", "TH", "TD", "TD"], cells.Select(c => pdf.Name(c, "S")));
        Assert.Equal(["O=Table Scope=Column", "O=Table Scope=Column", "O=Table Scope=Row RowSpan=3", "", "O=Table ColSpan=2"], cells.Select(Attributes));

        string Attributes(IToken cell) => !((DictionaryToken)pdf.Resolve(cell)).Data.TryGetValue("A", out var attributes) ? ""
            : string.Join(" ", ((DictionaryToken)pdf.Resolve(attributes)).Data.Select(a => $"{a.Key}={a.Value.ToString()!.TrimStart('/')}"));
    }

    [Fact]
    public void Empty_cells_stay_but_other_empty_elements_do_not()
    {
        using var pdf = Write((document, page) =>
        {
            var emptyRow = document.Root.AddChild(StructureType.Table).AddChild(StructureType.TableBody).AddChild(StructureType.TableRow);
            emptyRow.AddChild(StructureType.Cell);
            document.Root.AddChild(StructureType.Paragraph);
            var body = document.Root.AddChild(StructureType.Table).AddChild(StructureType.TableBody);
            var row = body.AddChild(StructureType.TableRow);
            foreach (var text in new[] { "a", "", "c" })
            {
                var cell = row.AddChild(StructureType.Cell);
                if (text.Length > 0) Draw(page, cell.AddChild(StructureType.Paragraph), text);
                else cell.AddChild(StructureType.Paragraph);
            }
            body.AddChild(StructureType.TableRow).AddChild(StructureType.Cell).ColumnSpan = 3;
        });

        var table = Single(pdf, pdf.Get(pdf.Catalog, "StructTreeRoot/K"));
        var rows = Children(pdf, Single(pdf, table));
        Assert.Equal([3, 1], rows.Select(r => Children(pdf, r).Count));
        Assert.Equal([1, 0, 1], Children(pdf, rows[0]).Select(c => Children(pdf, c).Count));
    }

    /// <summary>PDF/UA requires a body in every table that has a header or totals.</summary>
    [Fact]
    public void A_table_keeps_its_body_even_without_rows()
    {
        using var pdf = Write((document, page) =>
        {
            var table = document.Root.AddChild(StructureType.Table);
            Draw(page, table.AddChild(StructureType.TableHead).AddChild(StructureType.TableRow).AddChild(StructureType.HeaderCell), "Item");
            table.AddChild(StructureType.TableBody);
            table.AddChild(StructureType.TableFoot);
        });

        Assert.Equal(["THead", "TBody"], Children(pdf, Single(pdf, pdf.Get(pdf.Catalog, "StructTreeRoot/K"))).Select(c => pdf.Name(c, "S")));
    }

    /// <summary>Without it, screen readers do not know whether the order matters. No validator notices.</summary>
    [Fact]
    public void Lists_state_their_numbering()
    {
        using var pdf = Write((document, page) =>
        {
            foreach (var numbering in Enum.GetValues<ListNumbering>())
            {
                var list = document.Root.AddChild(StructureType.List);
                list.Numbering = numbering;
                var item = list.AddChild(StructureType.ListItem);
                Draw(page, item.AddChild(StructureType.Label), "1.");
                // An item without text still has a body.
                item.AddChild(StructureType.ListBody).AddChild(StructureType.Paragraph);
                list.AddChild(StructureType.ListItem).AddChild(StructureType.ListBody);
            }
        });

        var lists = Children(pdf, pdf.Get(pdf.Catalog, "StructTreeRoot/K"));
        Assert.Equal(["L None", "L Disc", "L Decimal", "L LowerAlpha", "L LowerRoman"], lists.Select(l => $"{pdf.Name(l, "S")} {pdf.Name(l, "A/ListNumbering")}"));
        Assert.All(lists, l => Assert.Equal("List", pdf.Name(l, "A/O")));
        // Items without anything are left out.
        Assert.Equal(["Lbl", "LBody"], Children(pdf, Single(pdf, lists[0])).Select(c => pdf.Name(c, "S")));
    }

    [Fact]
    public void Contents_have_their_own_tags() =>
        Assert.Equal(["TOC", "TOCI", "Reference", "Link"], new[] { StructureType.Contents, StructureType.ContentsItem, StructureType.Reference, StructureType.Link }.Select(t => StructureElement.NewDocument().AddChild(t).Tag));

    [Fact]
    public void Another_language_is_stated_on_its_element()
    {
        using var pdf = Write((document, page) =>
        {
            var paragraph = document.Root.AddChild(StructureType.Paragraph);
            Draw(page, paragraph, "Hello ");
            var span = paragraph.AddChild(StructureType.Span);
            span.Language = "fr-FR";
            Draw(page, span, "Bonjour");
        });

        var paragraph = Single(pdf, pdf.Get(pdf.Catalog, "StructTreeRoot/K"));
        var span = pdf.Get(paragraph, "K/1");
        Assert.Equal(("Span", "fr-FR"), (pdf.Name(span, "S"), pdf.Get<StringToken>(span, "Lang").Data));
        Assert.False(((DictionaryToken)paragraph).Data.ContainsKey("Lang"));
    }

    [Fact]
    public void A_wrong_language_code_is_refused() =>
        Assert.Contains("'German'", Assert.Throws<DocumentException>(() => StructureElement.NewDocument().AddChild(StructureType.Span).Language = "German").Message);

    [Fact]
    public void Headers_and_footers_are_marked_as_such()
    {
        using var pdf = Write((document, page) =>
        {
            Draw(page, document.Root.AddChild(StructureType.Paragraph), "a");
            page.FillDecoration(0, 0, 10, 10, default);
            page.Decoration = DecorationKind.Header;
            page.DrawDecorationText(10, 10, 8, default, Shape("Header"));
            page.Decoration = DecorationKind.Footer;
            page.DrawDecorationText(10, 90, 8, default, Shape("Footer"));
        });

        var content = PdfInspector.Text(pdf.Get<StreamToken>(pdf.Catalog, "Pages/Kids/0/Contents"));
        Assert.Equal(["/Artifact BMC", "/Artifact<</Type/Pagination/Subtype/Header>>BDC", "/Artifact<</Type/Pagination/Subtype/Footer>>BDC"],
            content.Split('\n').Where(l => l.Contains("Artifact")).Select(l => l.Replace(" /", "/").Replace("> ", ">")));
    }

    [Fact]
    public void A_figure_without_a_description_is_refused()
    {
        var error = Assert.Throws<DocumentException>(() => Write((document, page) => Draw(page, document.Root.AddChild(StructureType.Figure), "a")));
        Assert.Contains("page 1", error.Message);
        Assert.Contains("description", error.Message);

        error = Assert.Throws<DocumentException>(() => Write((document, page) =>
        {
            var figure = document.Root.AddChild(StructureType.Figure);
            figure.Description = new string('a', 40_000);
            Draw(page, figure, "a");
        }));
        Assert.Contains("32,767 bytes", error.Message);

        using var pdf = Write((document, page) =>
        {
            var figure = document.Root.AddChild(StructureType.Figure);
            figure.Description = "Größe";
            Draw(page, figure, "a");
        });
        Assert.Equal("Größe", pdf.Get<HexToken>(pdf.Catalog, "StructTreeRoot/K/K/0/Alt").Data);
    }

    private static List<IToken> Children(PdfInspector pdf, IToken element) =>
        !((DictionaryToken)pdf.Resolve(element)).Data.TryGetValue("K", out var children) ? []
        : [.. ((ArrayToken)pdf.Resolve(children)).Data];

    private static IToken Single(PdfInspector pdf, IToken element) => pdf.Resolve(Assert.Single(Children(pdf, element)));

    private static ShapedRun Shape(string text) => Assert.Single(SampleDocuments.Shape(DefaultFonts.Regular, text, "en"));

    private static void Draw(PageCanvas page, StructureElement element, string text) => page.DrawText(element, 10, 50, 12, default, Shape(text));

    private static PdfInspector Write(Action<DocumentWriter, PageCanvas> draw)
    {
        var stream = new MemoryStream();
        var document = new DocumentWriter(stream, SampleDocuments.Properties("Structure", "en"));
        draw(document, document.BeginPage(200, 100));
        document.Finish();
        return new PdfInspector(stream.ToArray());
    }
}
