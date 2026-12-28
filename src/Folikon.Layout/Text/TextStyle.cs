using Folikon.Core.Documents;
using Folikon.Core.Fonts;

namespace Folikon.Layout.Text;

/// <summary>Up to four fonts that belong together.</summary>
internal sealed class FontFamily(FontFace regular, FontFace? bold = null, FontFace? italic = null, FontFace? boldItalic = null)
{
    public static FontFamily BuiltIn { get; } = new(DefaultFonts.Regular, DefaultFonts.Bold, DefaultFonts.Italic, DefaultFonts.BoldItalic);

    public string Name => regular.FamilyName;

    /// <summary>The font for a style. Browsers imitate a missing one, which looks bad in print, so here it is an error.</summary>
    public FontFace Get(bool isBold, bool isItalic) => Find(isBold, isItalic) ?? throw new DocumentException(
        $"The font family '{Name}' has no {(isBold ? isItalic ? "bold italic" : "bold" : "italic")} font, but the document uses that style. Add the font file for it to the family, or use another style.");

    /// <summary>The font for a style, or the regular one if there is none.</summary>
    public FontFace GetClosest(bool isBold, bool isItalic) => Find(isBold, isItalic) ?? regular;

    /// <summary>The style that the family has and that is closest to a wanted one.</summary>
    public (bool IsBold, bool IsItalic) ClosestStyle(bool isBold, bool isItalic) =>
        Find(isBold, isItalic) is not null ? (isBold, isItalic) : isBold && bold is not null ? (true, false) : isItalic && italic is not null ? (false, true) : (false, false);

    private FontFace? Find(bool isBold, bool isItalic) => isBold ? isItalic ? boldItalic : bold : isItalic ? italic : regular;
}

/// <summary>How text looks. Sizes are in points.</summary>
/// <param name="Language">A BCP 47 code, which decides about letter forms and the voice of screen readers.</param>
/// <param name="LineHeight">The distance from one line to the next, as a multiple of the size.</param>
internal sealed record TextStyle(FontFamily Font, double Size, RgbColor Color, string Language, bool Bold = false, bool Italic = false, double LineHeight = 1.4, bool IsUnderlined = false)
{
    /// <summary>
    /// The room above and below the baseline. As in CSS, what the line height adds to the font's own height
    /// is divided equally. Only the font of the style counts, so that a single foreign character does not move lines.
    /// </summary>
    public (double Above, double Below) Extent()
    {
        var font = Font.Get(Bold, Italic);
        double ascent = font.Ascender * Size / font.UnitsPerEm, descent = -font.Descender * Size / font.UnitsPerEm;
        var extra = (LineHeight * Size - ascent - descent) / 2;
        return (ascent + extra, descent + extra);
    }
}

/// <summary>Where a part of a paragraph leads.</summary>
/// <param name="Target">The place or address.</param>
/// <param name="Description">What readers show and say about it, or null if the text says enough.</param>
internal sealed record InlineLink(LinkTarget Target, string? Description);

/// <summary>Part of a paragraph in one style.</summary>
internal abstract record Inline(TextStyle Style)
{
    /// <summary>Parts next to each other with the same link are one link.</summary>
    public InlineLink? Link { get; init; }

    public abstract string TextFor(LayoutContext context);
}

internal sealed record TextInline(string? Text, TextStyle Style) : Inline(Style)
{
    public override string TextFor(LayoutContext context) => Text ?? "";
}

/// <summary>The number of the page it is on.</summary>
internal sealed record PageNumberInline(TextStyle Style) : Inline(Style)
{
    public override string TextFor(LayoutContext context) => context.UsePageNumber().ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>The number of pages in the document.</summary>
internal sealed record PageCountInline(TextStyle Style) : Inline(Style)
{
    public override string TextFor(LayoutContext context) => context.NeedPageCount().ToString(System.Globalization.CultureInfo.InvariantCulture);
}

internal enum HorizontalAlignment { Left, Center, Right }

internal static class HorizontalAlignmentExtensions
{
    /// <summary>How far something moves to the right if this much of the width is free.</summary>
    public static double OffsetIn(this HorizontalAlignment alignment, double free) => alignment switch
    {
        HorizontalAlignment.Center => free / 2,
        HorizontalAlignment.Right => free,
        _ => 0,
    };
}
