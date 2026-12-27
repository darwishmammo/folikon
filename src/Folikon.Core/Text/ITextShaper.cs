using Folikon.Core.Fonts;

namespace Folikon.Core.Text;

internal enum TextDirection { LeftToRight, RightToLeft }

/// <summary>A glyph with its place in the line. Distances are in font units.</summary>
/// <param name="GlyphId">The glyph's number in the font. 0 means the font lacks the character.</param>
/// <param name="Cluster">Index of the first UTF-16 character this glyph represents.</param>
/// <param name="AdvanceX">Distance to the next glyph.</param>
/// <param name="OffsetX">Horizontal shift from the normal position, used for accents.</param>
/// <param name="OffsetY">Vertical shift from the baseline; positive is up.</param>
internal readonly record struct ShapedGlyph(ushort GlyphId, int Cluster, int AdvanceX, int OffsetX, int OffsetY);

internal sealed record ShapedRun(FontFace Font, string Text, IReadOnlyList<ShapedGlyph> Glyphs);

/// <summary>
/// Turns text into positioned glyphs. All text measuring goes through this interface, so that an
/// add-on can replace it to support more scripts.
/// </summary>
internal interface ITextShaper
{
    /// <summary>Shapes text of one script. The language is a BCP 47 code such as "de" or "sr-Latn-RS".</summary>
    ShapedRun Shape(string text, FontFace font, string language, TextDirection direction);
}
