using Folikon.Core.Fonts;
using Folikon.Core.Text;

namespace Folikon.Core.Drawing;

/// <summary>The fonts for text in pictures, which are those of the document. Files only name fonts, and other computers may not have them.</summary>
internal interface IPictureFonts
{
    /// <summary>Equal for equal fonts. A picture is stored once for each.</summary>
    object Key { get; }

    /// <summary>The font that most letters have.</summary>
    FontFace Get(bool isBold, bool isItalic);

    /// <summary>Turns text without line breaks into glyphs.</summary>
    IReadOnlyList<ShapedRun> Shape(string text, bool isBold, bool isItalic);
}

/// <summary>The built-in font, for measuring before the fonts of the document are known.</summary>
internal sealed class BuiltInPictureFonts : IPictureFonts
{
    private readonly OpenTypeShaper _shaper = new();

    public object Key => typeof(BuiltInPictureFonts);

    public FontFace Get(bool isBold, bool isItalic) => isBold ? isItalic ? DefaultFonts.BoldItalic : DefaultFonts.Bold : isItalic ? DefaultFonts.Italic : DefaultFonts.Regular;

    public IReadOnlyList<ShapedRun> Shape(string text, bool isBold, bool isItalic) =>
        new TextPreparer(_shaper, new(Get(isBold, isItalic)), MissingCharacterPolicy.Substitute, _ => { }).Prepare(text, "en");
}
