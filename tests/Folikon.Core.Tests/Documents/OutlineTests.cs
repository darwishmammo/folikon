using Folikon.Core.Documents;
using Folikon.Core.Fonts;
using Folikon.Tests.Shared;
using UglyToad.PdfPig.Tokens;

namespace Folikon.Core.Tests.Documents;

public class OutlineTests
{
    [Fact]
    public void Bookmarks_follow_the_levels()
    {
        using var pdf = Write(isOpen: false, ("Eins", 1), ("Größe", 2), ("Drei", 2), ("Vier", 1));

        // PdfPig follows First and Next.
        Assert.True(pdf.Pdf.TryGetBookmarks(out var bookmarks));
        Assert.Equal(["Eins", "Vier"], bookmarks.Roots.Select(r => r.Title));
        Assert.Equal(["Größe", "Drei"], bookmarks.Roots[0].Children.Select(r => r.Title));
        Assert.Empty(bookmarks.Roots[1].Children);

        var root = Reference(pdf.Catalog, "Outlines");
        var (first, last) = (Reference(pdf.Resolve(root), "First"), Reference(pdf.Resolve(root), "Last"));
        var (child1, child2) = (Reference(pdf.Resolve(first), "First"), Reference(pdf.Resolve(first), "Last"));
        Assert.Equal(["Eins", "Vier", "Größe", "Drei"], new[] { first, last, child1, child2 }.Select(Title));
        Assert.Equal((root.Data, root.Data, first.Data, first.Data), (Data(first, "Parent"), Data(last, "Parent"), Data(child1, "Parent"), Data(child2, "Parent")));
        Assert.Equal((last.Data, first.Data, child2.Data, child1.Data), (Data(first, "Next"), Data(last, "Prev"), Data(child1, "Next"), Data(child2, "Prev")));
        Assert.All([(first, "Prev"), (last, "Next"), (child1, "Prev"), (child2, "Next"), (last, "First"), (last, "Count")], m => Assert.False(((DictionaryToken)pdf.Resolve(m.Item1)).Data.ContainsKey(m.Item2)));
        // Two are visible. A negative number means closed, and says how many appear when it is opened.
        Assert.Equal((2, -2), (pdf.Number(root, "Count"), pdf.Number(first, "Count")));
        Assert.Equal("place-1", pdf.Get<StringToken>(child1, "Dest").Data);
        Assert.False(pdf.Catalog.Data.ContainsKey("PageMode"));

        string Title(IToken entry) => pdf.Get(entry, "Title") is StringToken text ? text.Data : ((HexToken)pdf.Get(entry, "Title")).Data;
        object Data(IToken entry, string key) => Reference(pdf.Resolve(entry), key).Data;
    }

    [Fact]
    public void The_panel_only_opens_if_asked()
    {
        using var open = Write(isOpen: true, ("One", 1));
        Assert.Equal("UseOutlines", open.Name(open.Catalog, "PageMode"));
        using var empty = Write(isOpen: true);
        Assert.False(empty.Catalog.Data.ContainsKey("PageMode"));
        Assert.False(empty.Catalog.Data.ContainsKey("Outlines"));
    }

    /// <summary>Contents may leave out headings, and then the levels do not follow each other.</summary>
    [Fact]
    public void Missing_levels_do_not_lose_entries()
    {
        using var pdf = Write(isOpen: false, ("a", 3), ("b", 2), ("c", 6), ("d", 5), ("e", 1), ("f", 3));
        Assert.True(pdf.Pdf.TryGetBookmarks(out var bookmarks));
        Assert.Equal("a b(c d) e(f)", string.Join(" ", bookmarks.Roots.Select(Show)));

        static string Show(UglyToad.PdfPig.Outline.BookmarkNode node) => node.Children.Count == 0 ? node.Title : $"{node.Title}({string.Join(" ", node.Children.Select(Show))})";
    }

    private static IndirectReferenceToken Reference(IToken dictionary, string key) => Assert.IsType<IndirectReferenceToken>(((DictionaryToken)dictionary).Data[key]);

    private static PdfInspector Write(bool isOpen, params (string Title, int Level)[] entries)
    {
        var stream = new MemoryStream();
        var document = new DocumentWriter(stream, SampleDocuments.Properties("Outline", "en"));
        var page = document.BeginPage(200, 300);
        page.DrawText(document.Root.AddChild(StructureType.Paragraph), 10, 50, 12, default, Assert.Single(SampleDocuments.Shape(DefaultFonts.Regular, "Text", "en")));
        foreach (var (i, _) in entries.Index()) page.AddDestination($"place-{i}", 10 * i);
        document.SetOutline([.. entries.Select((e, i) => new OutlineEntry(e.Title, e.Level, $"place-{i}"))], isOpen);
        document.Finish();
        return new PdfInspector(stream.ToArray());
    }
}
