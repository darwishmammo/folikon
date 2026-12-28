using Folikon.Core.Fonts;
using Folikon.Core.Objects;
using Folikon.Core.Text;

namespace Folikon.Core.Documents;

/// <summary>Writes the glyphs of a line, inside of a text object whose font and place are already set.</summary>
internal static class GlyphWriter
{
    public static void Write(PdfOutput output, IReadOnlyList<EncodedCluster> clusters, double size, FontFace font)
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

        void Operator(string name, params ReadOnlySpan<PdfObject> operands)
        {
            foreach (var operand in operands) operand.WriteTo(output);
            output.WriteToken(name);
            output.WriteAscii("\n");
        }
    }
}
