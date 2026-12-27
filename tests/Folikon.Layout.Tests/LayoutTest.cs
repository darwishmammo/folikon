using Folikon.Core;
using Folikon.Core.Documents;
using Folikon.Core.Fonts;
using Folikon.Core.Tests;
using Folikon.Core.Text;
using Folikon.Layout.Text;
using Folikon.Tests.Shared;

namespace Folikon.Layout.Tests;

/// <summary>Helpers to lay out single blocks and to look at the result.</summary>
internal static class LayoutTest
{
    public static readonly FontFamily Noto = new(DefaultFonts.Regular, DefaultFonts.Bold, DefaultFonts.Italic, DefaultFonts.BoldItalic);
    public static readonly TextStyle Style = new(Noto, 10, new(0, 0, 0), "de-DE");

    public static LayoutContext Context(List<Diagnostic>? reported = null) =>
        new([], reported is null ? MissingCharacterPolicy.Fail : MissingCharacterPolicy.Substitute, reported is null ? _ => { } : reported.Add);

    public static ParagraphBlock Paragraph(string? text, HorizontalAlignment alignment = HorizontalAlignment.Left, Wrapping wrapping = Wrapping.Anywhere, TextStyle? style = null) =>
        new([new TextInline(text, style ?? Style)], alignment, wrapping: wrapping);

    /// <summary>The lines of a paragraph that has all the height it needs.</summary>
    public static IReadOnlyList<TextLine> Lines(ParagraphBlock paragraph, double width) =>
        ((ParagraphFragment)paragraph.Place(new(width, 1_000_000, IsFresh: true), Context()).Part!).Lines;

    /// <summary>Draws a block on as many pages as it needs, starting at the top left corner of each.</summary>
    public static PdfInspector Draw(Block block, double width, double height)
    {
        var stream = new MemoryStream();
        var document = new DocumentWriter(stream, SampleDocuments.Properties("Layout", "de-DE"));
        block.AddStructure(document.Root);
        var context = Context();
        for (Block? rest = block; rest is not null;)
        {
            var placement = rest.Place(new(width, height, IsFresh: true), context);
            placement.Part!.Draw(document.BeginPage(width, height), 0, 0);
            rest = placement.Rest;
        }
        document.Finish();
        return new PdfInspector(stream.ToArray());
    }

    /// <summary>The text of each line on a page, from top to bottom, exactly as stored.</summary>
    public static List<string> LinesOf(PdfInspector pdf, int page = 1) =>
        [.. pdf.Pdf.GetPage(page).Letters.GroupBy(l => Math.Round(l.StartBaseLine.Y, 2)).OrderByDescending(g => g.Key).Select(g => string.Concat(g.Select(l => l.Value)))];
}
