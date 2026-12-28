using Folikon.Core.Objects;
using Folikon.Core.Text;

namespace Folikon.Core.Documents;

/// <summary>Writes the glyphs of a line, inside of a text object whose font and place are already set.</summary>
internal static class GlyphWriter
{
    /// <param name="output">Where to write.</param>
    /// <param name="font">The font, which already knows these glyphs.</param>
    /// <param name="run">The glyphs and the text they stand for.</param>
    /// <param name="size">The size of the font.</param>
    public static void Write(PdfOutput output, EmbeddedFont font, ShapedRun run, double size)
    {
        // Positions in font units: where the viewer will draw next, and where the text really is.
        int viewer = 0, text = 0, rise = 0;
        var isLineOpen = false;
        double unitsPerEm = font.Face.UnitsPerEm;

        for (var start = 0; start < run.Glyphs.Length;)
        {
            var end = EmbeddedFont.EndOfCluster(run, start);
            var actualText = font.ActualTextOf(run, start, end);
            if (actualText is not null)
            {
                EndLine();
                output.WriteName("Span");
                output.WriteToken("<<"u8);
                output.WriteName("ActualText");
                PdfString.FromText(actualText).WriteTo(output);
                output.WriteToken(">>"u8);
                output.WriteOperator("BDC"u8);
            }
            for (; start < end; start++)
            {
                var glyph = run.Glyphs[start];
                if (glyph.OffsetY != rise)
                {
                    EndLine();
                    rise = glyph.OffsetY;
                    output.WriteReal(rise * size / unitsPerEm);
                    output.WriteOperator("Ts"u8);
                }
                if (!isLineOpen) output.WriteToken("["u8);
                isLineOpen = true;
                var target = text + glyph.OffsetX;
                if (target != viewer) output.WriteReal((viewer - target) * 1000.0 / unitsPerEm);
                output.WriteToken("<"u8);
                output.WriteHex([(byte)(glyph.GlyphId >> 8), (byte)glyph.GlyphId]);
                output.WriteToken(">"u8);
                viewer = target + font.Face.GetAdvance(glyph.GlyphId);
                text += glyph.AdvanceX;
            }
            if (actualText is not null)
            {
                EndLine();
                output.WriteOperator("EMC"u8);
            }
        }
        EndLine();
        if (rise != 0)
        {
            output.WriteInteger(0);
            output.WriteOperator("Ts"u8);
        }

        void EndLine()
        {
            if (!isLineOpen) return;
            isLineOpen = false;
            output.WriteToken("]"u8);
            output.WriteOperator("TJ"u8);
        }
    }
}
