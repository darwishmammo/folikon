namespace Folikon.Core.Fonts;

/// <summary>Noto Sans, which ships with Folikon so that documents never depend on installed fonts.</summary>
internal static class DefaultFonts
{
    private static readonly Lazy<FontFace> LazyRegular = new(() => Load("NotoSans-Regular.ttf"));
    private static readonly Lazy<FontFace> LazyBold = new(() => Load("NotoSans-Bold.ttf"));
    private static readonly Lazy<FontFace> LazyItalic = new(() => Load("NotoSans-Italic.ttf"));
    private static readonly Lazy<FontFace> LazyBoldItalic = new(() => Load("NotoSans-BoldItalic.ttf"));

    public static FontFace Regular => LazyRegular.Value;
    public static FontFace Bold => LazyBold.Value;
    public static FontFace Italic => LazyItalic.Value;
    public static FontFace BoldItalic => LazyBoldItalic.Value;

    private static FontFace Load(string file) => FontFace.Load(Resources.Read("Fonts." + file));
}
