using Folikon.Core.Drawing;
using Folikon.Core.Fonts;
using Folikon.Core.Text;

namespace Folikon.Layout.Text;

/// <summary>Gives text in pictures the fonts and the language of the document.</summary>
internal sealed class PictureFonts(LayoutContext context, TextStyle style) : IPictureFonts
{
    public object Key => (style.Font, style.Language);

    public FontFace Get(bool isBold, bool isItalic)
    {
        (isBold, isItalic) = style.Font.ClosestStyle(isBold, isItalic);
        return style.Font.Get(isBold, isItalic);
    }

    public IReadOnlyList<ShapedRun> Shape(string text, bool isBold, bool isItalic)
    {
        // A chart may be bold where the document never is, so a missing style is no reason to stop.
        (isBold, isItalic) = style.Font.ClosestStyle(isBold, isItalic);
        return context.Shape(text, style with { Bold = isBold, Italic = isItalic });
    }

    /// <summary>Finds characters that no font has while the page is laid out, so that an error comes before anything is written.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="name">What to call it in the error.</param>
    public void Check(VectorPicture picture, string name)
    {
        foreach (var span in picture.Texts)
        {
            try { Shape(span.Text, span.IsBold, span.IsItalic); }
            catch (MissingCharacterException e) { throw new MissingCharacterException($"In the image '{name}': {e.Message}"); }
        }
    }
}
