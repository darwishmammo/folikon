using Folikon.Core;
using Folikon.Core.Fonts;

namespace Folikon;

/// <summary>
/// Up to four fonts that belong together. Fonts can be shared by documents and threads. Load them once,
/// for example when a program starts.
/// </summary>
public sealed class FontFamily
{
    private FontFamily(Layout.Text.FontFamily fonts) => Fonts = fonts;

    /// <summary>Noto Sans, which contains all letters of the official languages of the European Union.</summary>
    public static FontFamily BuiltIn { get; } = new(Layout.Text.FontFamily.BuiltIn);

    /// <summary>The name of the family, as stored in the font.</summary>
    public string Name => Fonts.Name;

    internal Layout.Text.FontFamily Fonts { get; }

    /// <summary>Loads a family from .ttf or .otf files.</summary>
    /// <param name="regular">The file for ordinary text.</param>
    /// <param name="bold">The file for bold text. Headings and table headers are bold.</param>
    /// <param name="italic">The file for italic text.</param>
    /// <param name="boldItalic">The file for text that is both.</param>
    /// <exception cref="FontException">A file is not a font, is damaged, or may not be embedded.</exception>
    public static FontFamily FromFiles(string regular, string? bold = null, string? italic = null, string? boldItalic = null)
    {
        ArgumentNullException.ThrowIfNull(regular);
        return new(new(Load(regular), LoadOptional(bold), LoadOptional(italic), LoadOptional(boldItalic)));

        static FontFace? LoadOptional(string? path) => path is null ? null : Load(path);

        static FontFace Load(string path)
        {
            var data = File.ReadAllBytes(path);
            try { return FontFace.Load(data); }
            catch (FontException e) { throw new FontException($"'{Path.GetFileName(path)}': {e.Message}", e); }
        }
    }

    /// <summary>
    /// Loads a family that is installed on this computer. Another computer, such as a server, may not have it, or another
    /// version of it, and then the same document looks different or gives an error. With <see cref="FromFiles"/> and files
    /// that belong to the program, it is the same everywhere.
    /// </summary>
    /// <param name="name">The name of the family, such as "Segoe UI". Capital letters make no difference.</param>
    /// <exception cref="FontException">There is no such font, or it may not be embedded.</exception>
    public static FontFamily Installed(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var fonts = InstalledFonts.OfThisComputer;
        if (InstalledFonts.Find(name, fonts) is not { } files)
        {
            var similar = Suggestions.For(name, fonts.SelectMany(f => new[] { f.Family, f.SmallFamily }).Distinct(StringComparer.OrdinalIgnoreCase));
            throw new FontException($"The font '{name}' is not installed on this computer. {(similar.Count > 0 ? $"Similar names are {string.Join(", ", similar.Select(n => $"'{n}'"))}. " : "")}To use the same font on every computer, load it with FontFamily.FromFiles.");
        }
        // A collection has all styles in one file.
        var data = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        return new(new(Load(files.Regular)!, Load(files.Bold), Load(files.Italic), Load(files.BoldItalic)));

        FontFace? Load(InstalledFont? font)
        {
            if (font is null) return null;
            if (!data.TryGetValue(font.Path, out var file)) data[font.Path] = file = File.ReadAllBytes(font.Path);
            try { return FontFace.Load(file, font.Index); }
            catch (FontException e) { throw new FontException($"'{Path.GetFileName(font.Path)}': {e.Message}", e); }
        }
    }

    /// <summary>Loads a family from the contents of .ttf or .otf files.</summary>
    /// <param name="regular">The font for ordinary text.</param>
    /// <param name="bold">The font for bold text. Headings and table headers are bold.</param>
    /// <param name="italic">The font for italic text.</param>
    /// <param name="boldItalic">The font for text that is both.</param>
    /// <exception cref="FontException">The data is not a font, is damaged, or may not be embedded.</exception>
    public static FontFamily FromBytes(byte[] regular, byte[]? bold = null, byte[]? italic = null, byte[]? boldItalic = null)
    {
        ArgumentNullException.ThrowIfNull(regular);
        return new(new(FontFace.Load(regular), Load(bold), Load(italic), Load(boldItalic)));

        static FontFace? Load(byte[]? data) => data is null ? null : FontFace.Load(data);
    }
}
