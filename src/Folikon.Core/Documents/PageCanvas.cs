using Folikon.Core.Fonts;
using Folikon.Core.Objects;
using Folikon.Core.Text;

namespace Folikon.Core.Documents;

internal readonly record struct RgbColor(byte R, byte G, byte B);

/// <summary>
/// Draws on one page. Positions are in points (1/72 inch) from the top left corner, and text is
/// placed by its baseline. Everything drawn is either tagged with its meaning or marked as
/// decoration, so an untagged document cannot be made by accident.
/// </summary>
internal sealed class PageCanvas
{
    private readonly Func<FontFace, (string Name, EmbeddedFont Font)> _findFont;
    private readonly SortedDictionary<string, PdfReference> _fonts = new(StringComparer.Ordinal);
    private readonly List<StructureElement> _contentOwners = [];
    private readonly double _height;
    private readonly int _pageIndex;

    internal PageCanvas(int pageIndex, double width, double height, Func<FontFace, (string Name, EmbeddedFont Font)> findFont)
    {
        (_pageIndex, Width, _height, _findFont) = (pageIndex, width, height, findFont);
    }

    public double Width { get; }
    public double Height => _height;

    internal PdfOutput Content { get; } = new();
    internal IReadOnlyDictionary<string, PdfReference> Fonts => _fonts;

    /// <summary>For each piece of tagged content, by number, the element it belongs to.</summary>
    internal IReadOnlyList<StructureElement> ContentOwners => _contentOwners;

    internal bool IsFinished { get; set; }

    /// <summary>Draws text that is part of the document's content.</summary>
    public void DrawText(StructureElement element, double x, double y, double size, RgbColor color, ShapedRun run)
    {
        if (element.Type == StructureType.Document)
            throw new ArgumentException("Text cannot be added to the document itself. Add a heading or paragraph with AddChild and draw into that.", nameof(element));
        CheckNotFinished();
        var id = _contentOwners.Count;
        Operator("BDC", new PdfName(element.Tag), new PdfDictionary { ["MCID"] = new PdfInteger(id) });
        WriteText(x, y, size, color, run);
        Operator("EMC");
        _contentOwners.Add(element);
        element.AddContent(_pageIndex, id);
    }

    /// <summary>Draws text that screen readers skip, such as page numbers.</summary>
    public void DrawDecorationText(double x, double y, double size, RgbColor color, ShapedRun run)
    {
        CheckNotFinished();
        Operator("BMC", new PdfName("Artifact"));
        WriteText(x, y, size, color, run);
        Operator("EMC");
    }

    /// <summary>Fills a rectangle, for lines and backgrounds. Screen readers skip it.</summary>
    public void FillDecoration(double x, double y, double width, double height, RgbColor color)
    {
        CheckNotFinished();
        Operator("BMC", new PdfName("Artifact"));
        SetColor(color);
        Operator("re", new PdfReal(x), new PdfReal(_height - y - height), new PdfReal(width), new PdfReal(height));
        Operator("f");
        Operator("EMC");
    }

    private void CheckNotFinished()
    {
        if (IsFinished) throw new InvalidOperationException("This page is finished, because a later page was started or the document was completed. Draw on the current page.");
    }

    private void WriteText(double x, double y, double size, RgbColor color, ShapedRun run)
    {
        var (name, font) = _findFont(run.Font);
        _fonts[name] = font.Reference;

        Operator("BT");
        SetColor(color);
        Operator("Tf", new PdfName(name), new PdfReal(size));
        Operator("Td", new PdfReal(x), new PdfReal(_height - y));
        WriteGlyphs(font.Encode(run), size, run.Font);
        Operator("ET");
    }

    private void WriteGlyphs(IReadOnlyList<EncodedCluster> clusters, double size, FontFace font)
    {
        // Positions in font units: where the viewer will draw next, and where the text really is.
        int viewer = 0, text = 0, rise = 0;
        PdfArray? line = null;

        foreach (var cluster in clusters)
        {
            if (cluster.ActualText is not null)
            {
                EndLine();
                Operator("BDC", new PdfName("Span"), new PdfDictionary { ["ActualText"] = PdfString.FromText(cluster.ActualText) });
            }
            foreach (var glyph in cluster.Glyphs)
            {
                if (glyph.OffsetY != rise)
                {
                    EndLine();
                    rise = glyph.OffsetY;
                    Operator("Ts", new PdfReal(rise * size / font.UnitsPerEm));
                }
                line ??= [];
                var target = text + glyph.OffsetX;
                if (target != viewer) line.Add(new PdfReal((viewer - target) * 1000.0 / font.UnitsPerEm));
                line.Add(PdfString.FromBytes([(byte)(glyph.GlyphId >> 8), (byte)glyph.GlyphId]));
                viewer = target + font.GetAdvance(glyph.GlyphId);
                text += glyph.AdvanceX;
            }
            if (cluster.ActualText is not null)
            {
                EndLine();
                Operator("EMC");
            }
        }
        EndLine();
        if (rise != 0) Operator("Ts", new PdfInteger(0));

        void EndLine()
        {
            if (line is not null) Operator("TJ", line);
            line = null;
        }
    }

    private void SetColor(RgbColor color) =>
        Operator("rg", new PdfReal(color.R / 255.0), new PdfReal(color.G / 255.0), new PdfReal(color.B / 255.0));

    private void Operator(string name, params ReadOnlySpan<PdfObject> operands)
    {
        foreach (var operand in operands) operand.WriteTo(Content);
        Content.WriteToken(name);
        Content.WriteAscii("\n");
    }
}
