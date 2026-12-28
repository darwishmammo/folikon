using Folikon.Core.Tests;
using UglyToad.PdfPig.Tokens;

namespace Folikon.Tests;

public class ListTests
{
    [Fact]
    public void Nested_lists_change_their_labels()
    {
        Assert.Equal(["•a", "–b", "·c", "•d", "•e"], Lines(doc => doc.List(l =>
        {
            l.Item(i => { i.Paragraph("a"); i.List(m => m.Item(j => { j.Paragraph("b"); j.List(n => n.Item(k => { k.Paragraph("c"); k.List(o => o.Item("d")); })); })); });
            l.Item("e");
        })));
        Assert.Equal(["1.a", "a)b", "i.c", "ii.d", "b)e", "2.f"], Lines(doc => doc.NumberedList(l =>
        {
            l.Item(i => { i.Paragraph("a"); i.NumberedList(m => { m.Item(j => { j.Paragraph("b"); j.NumberedList(n => { n.Item("c"); n.Item("d"); }); }); m.Item("e"); }); });
            l.Item("f");
        })));
        // Each kind counts for itself, also through boxes and other containers.
        Assert.Equal(["•a", "1.b", "–c"], Lines(doc => doc.List(l => l.Item(i => { i.Paragraph("a"); i.Box(b => b.NumberedList(m => m.Item(j => { j.Paragraph("b"); j.List(n => n.Item("c")); }))); }))));
    }

    /// <summary>Also if an item does not begin with a paragraph.</summary>
    [Fact]
    public void The_first_line_is_level_with_the_dot()
    {
        var image = ImageSource.FromBytes("<svg viewBox='0 0 30 30' xmlns='http://www.w3.org/2000/svg'><rect width='30' height='30' fill='red'/></svg>"u8.ToArray());
        using var pdf = DocumentTests.Create(doc => doc.List(l => l
            .Item(i => i.Table(t => t.HeaderRow(r => r.Cell("Table"))))
            .Item(i => i.Table([1], t => t.Column("Typed", x => x)))
            .Item(i => i.Box(b => b.Paragraph("Box")).Padding(9.Pt).Border())
            .Item(i => i.Row(r => { r.Item(c => c.Paragraph("Row")); r.Item(c => c.Paragraph("2")); }))
            .Item(i => i.Image(image, "a"))));
        var letters = pdf.Pdf.GetPage(1).Letters;
        var dots = letters.Where(l => l.Value == "•").Select(l => l.StartBaseLine.Y).ToList();
        Assert.Equal(5, dots.Count);
        foreach (var (text, dot) in new[] { "T", "T", "B", "R" }.Zip(dots))
            Assert.Contains(letters, l => l.Value == text && Math.Abs(l.StartBaseLine.Y - dot) < 0.01);
        // An image has no line of text, so it begins where the line with the dot begins.
        var picture = pdf.Pdf.GetPage(1).Paths[^1].GetBoundingRectangle()!.Value;
        Assert.InRange(picture.Top - dots[4], 8, 14);
    }

    [Fact]
    public void Labels_can_be_chosen()
    {
        Assert.Equal(["–a"], Lines(doc => doc.List(l => l.Item("a")).Style(ListStyle.Dashes)));
        Assert.Equal(["a)a"], Lines(doc => doc.List(l => l.Item("a")).Style(ListStyle.Letters)));
        Assert.Equal(["•a"], Lines(doc => doc.NumberedList(l => l.Item("a")).Style(ListStyle.Bullets)));
        Assert.Equal(["iii.a", "iv.b"], Lines(doc => doc.NumberedList(l => { l.Item("a"); l.Item("b"); l.Style(ListStyle.Roman).StartAt(3); })));
    }

    [Fact]
    public void Numbers_continue_where_you_say()
    {
        Assert.Equal(["27.a", "28.b"], Lines(doc => doc.NumberedList(l => { l.Item("a"); l.Item("b"); }).StartAt(27)));
        Assert.Equal(["z)a", "aa)b", "ab)c"], Lines(doc => doc.NumberedList(l => { l.Item("a"); l.Item("b"); l.Item("c"); }).Style(ListStyle.Letters).StartAt(26)));
        Assert.Equal(["zz)a", "aaa)b"], Lines(doc => doc.NumberedList(l => { l.Item("a"); l.Item("b"); }).Style(ListStyle.Letters).StartAt(702)));
        Assert.Equal(["mcmxciv.a", "mcmxcv.b"], Lines(doc => doc.NumberedList(l => { l.Item("a"); l.Item("b"); }).Style(ListStyle.Roman).StartAt(1994)));
        Assert.Equal(["0.a"], Lines(doc => doc.NumberedList(l => l.Item("a")).Style(ListStyle.Numbers).StartAt(0)));
        Assert.Equal(["2147483647.a", "2147483648.b"], Lines(doc => doc.NumberedList(l => { l.Item("a"); l.Item("b"); }).StartAt(int.MaxValue)));

        Assert.All([-1, 0], n => Assert.Throws<ArgumentOutOfRangeException>(() => Lines(doc => doc.NumberedList(l => l.Item("a")).StartAt(n))));
        Assert.Contains("ListStyle.Numbers", Assert.Throws<ArgumentOutOfRangeException>(() => Lines(doc => doc.NumberedList(l => l.Item("a")).StartAt(0))).Message);
        Assert.Throws<ArgumentOutOfRangeException>(() => Lines(doc => doc.NumberedList(l => l.Item("a")).Style(ListStyle.Numbers).StartAt(0).Style(ListStyle.Letters)));
        Assert.Throws<ArgumentOutOfRangeException>(() => Lines(doc => doc.List(l => l.Item("a")).Style((ListStyle)99)));
        Assert.Contains("StartAt", Assert.Throws<DocumentException>(() => Lines(doc => doc.List(l => l.Item("a")).StartAt(3))).Message);
    }

    /// <summary>No validator notices if something is missing here.</summary>
    [Fact]
    public void Lists_are_tagged_completely()
    {
        using var pdf = Create(doc => doc.List(l =>
        {
            l.Item("a");
            l.Item(i => { i.Paragraph("b"); i.NumberedList(n => n.Item("c")); i.NumberedList(n => n.Item("d")).Style(ListStyle.Letters); i.List(n => n.Item("e")).Style(ListStyle.Dashes); });
            l.Item((string?)null);
        }));
        Assert.Equal("L:Disc(LI(Lbl[•] LBody(P[a])) LI(Lbl[•] LBody(P[b] L:Decimal(LI(Lbl[1.] LBody(P[c]))) L:LowerAlpha(LI(Lbl[a)] LBody(P[d]))) L:None(LI(Lbl[–] LBody(P[e]))))) LI(Lbl[•] LBody))",
            Show(pdf, ((ArrayToken)pdf.Get(pdf.Catalog, "StructTreeRoot/K/K")).Data[0]));
    }

    [Fact]
    public void Lists_have_even_spacing()
    {
        double[] Distances(Action<ListBuilder> change, bool isNested)
        {
            using var pdf = Create(doc =>
            {
                doc.List(l =>
                {
                    l.Item("a");
                    l.Item(i => { i.Paragraph("b"); if (isNested) i.List(m => { m.Item("c"); m.Item("d"); }); });
                    l.Item("e");
                    change(l);
                });
                doc.Paragraph("f");
            });
            var lines = pdf.Pdf.GetPage(1).Letters.Select(l => Math.Round(l.StartBaseLine.Y, 2)).Distinct().ToList();
            return [.. lines.Zip(lines.Skip(1), (a, b) => Math.Round(a - b, 2))];
        }
        // Lines are 14 points apart. The space after a list is that after a paragraph.
        Assert.Equal([17, 17, 22], Distances(_ => { }, isNested: false));
        Assert.Equal([17, 17, 17, 17, 22], Distances(_ => { }, isNested: true));
        Assert.Equal([24, 24, 24, 24, 24], Distances(l => l.ItemSpacing(10), isNested: true).Select((d, i) => i == 4 ? d + 2 : d));
        Assert.Throws<ArgumentOutOfRangeException>(() => Distances(l => l.ItemSpacing(-1), isNested: false));
    }

    [Fact]
    public void Mistakes_are_named()
    {
        Assert.Contains("a list", Assert.Throws<DocumentException>(() => Lines(doc => doc.List(l => l.Item(i => i.PageBreak())))).Message);
        Assert.Equal("items", Assert.Throws<ArgumentNullException>(() => Lines(doc => doc.List(null!))).ParamName);
        Assert.Equal("items", Assert.Throws<ArgumentNullException>(() => Lines(doc => doc.NumberedList(null!))).ParamName);
        Assert.Equal("content", Assert.Throws<ArgumentNullException>(() => Lines(doc => doc.List(l => l.Item((Action<ContainerBuilder>)null!)))).ParamName);
    }

    /// <summary>The structure as text, such as "L(LI(Lbl[1.] LBody(P[a])))".</summary>
    private static string Show(PdfInspector pdf, IToken token)
    {
        var element = (DictionaryToken)pdf.Resolve(token);
        var contents = pdf.Pdf.GetPage(1).GetMarkedContents().Where(c => c.MarkedContentIdentifier >= 0).ToDictionary(c => c.MarkedContentIdentifier, c => string.Concat(c.Letters.Select(l => l.Value)));
        var name = pdf.Name(element, "S") + (element.Data.ContainsKey("A") ? $":{pdf.Name(element, "A/ListNumbering")}" : "");
        if (!element.Data.TryGetValue("K", out var kids)) return name;
        var children = ((ArrayToken)pdf.Resolve(kids)).Data;
        return children[0] is NumericToken ? $"{name}[{string.Concat(children.Select(c => contents[((NumericToken)c).Int]))}]" : $"{name}({string.Join(" ", children.Select(c => Show(pdf, c)))})";
    }

    private static List<string> Lines(Action<DocumentBuilder> build)
    {
        using var pdf = Create(build);
        return [.. pdf.Pdf.GetPage(1).Letters.GroupBy(l => Math.Round(l.StartBaseLine.Y, 1)).OrderByDescending(g => g.Key).Select(g => string.Concat(g.OrderBy(l => l.StartBaseLine.X).Select(l => l.Value)))];
    }

    private static PdfInspector Create(Action<DocumentBuilder> build) => new(Pdf.Create(doc =>
    {
        doc.Title("Lists").Culture("en-GB").Created(new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero));
        build(doc);
    }).ToArray());
}
