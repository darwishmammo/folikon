using Microsoft.Win32.SafeHandles;

namespace Folikon.Core.Fonts;

/// <summary>A font on this computer.</summary>
/// <param name="Index">Its number, if the file contains several.</param>
/// <param name="Family">The name of its family, which can have many styles.</param>
/// <param name="SmallFamily">The name that programs show which only know four styles, such as "Segoe UI Semibold".</param>
/// <param name="Weight">400 is usual, and 700 is bold.</param>
/// <param name="Width">5 is usual. Smaller ones are narrow.</param>
internal sealed record InstalledFont(string Path, int Index, string Family, string SmallFamily, int Weight, int Width, bool IsItalic);

/// <summary>The files for the styles of a family.</summary>
internal sealed record FontFiles(InstalledFont Regular, InstalledFont? Bold, InstalledFont? Italic, InstalledFont? BoldItalic);

/// <summary>Finds fonts by their names. Only the names are read, because computers can have thousands of fonts.</summary>
internal static class InstalledFonts
{
    private const int MostTables = 200, MostFontsInFile = 200, LargestTable = 1_000_000;

    private static readonly Lazy<IReadOnlyList<InstalledFont>> Installed = new(() => Read(SystemFolders));

    /// <summary>All fonts of this computer. They are only read once, so new ones are found after a restart of the program.</summary>
    public static IReadOnlyList<InstalledFont> OfThisComputer => Installed.Value;

    /// <summary>Where the operating system keeps fonts for everybody and for the current user.</summary>
    public static IReadOnlyList<string> SystemFolders
    {
        get
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string[] folders = OperatingSystem.IsWindows()
                ? [Environment.GetFolderPath(Environment.SpecialFolder.Fonts), Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts")]
                : OperatingSystem.IsMacOS()
                    ? ["/System/Library/Fonts", "/Library/Fonts", Join(home, "Library", "Fonts")]
                    : ["/usr/share/fonts", "/usr/local/share/fonts", Join(home, ".local", "share", "fonts"), Join(home, ".fonts")];
            return [.. folders.Where(f => f.Length > 0)];

            // A service can run without a user, and then there is no such folder.
            static string Join(string root, params string[] parts) => root.Length == 0 ? "" : Path.Combine([root, .. parts]);
        }
    }

    /// <summary>Reads the names of all fonts in some folders. What cannot be read is left out.</summary>
    public static IReadOnlyList<InstalledFont> Read(IReadOnlyList<string> folders)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 10 };
        var files = new List<string>();
        foreach (var folder in folders)
        {
            try { files.AddRange(Directory.EnumerateFiles(folder, "*", options).Where(f => Path.GetExtension(f).ToUpperInvariant() is ".TTF" or ".OTF" or ".TTC")); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        var fonts = new List<InstalledFont>();
        foreach (var file in files.Order(StringComparer.Ordinal))
        {
            try { fonts.AddRange(ReadFile(file)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or FontException) { }
        }
        return fonts;
    }

    /// <summary>The files for the usual, bold, italic and bold italic style of a family, or null if there is no such family.</summary>
    public static FontFiles? Find(string name, IReadOnlyList<InstalledFont> fonts)
    {
        name = name.Trim();
        var family = fonts.Where(f => f.Family.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (family.Count == 0) family = [.. fonts.Where(f => f.SmallFamily.Equals(name, StringComparison.OrdinalIgnoreCase))];
        if (Choose(400, isItalic: false) is not { } regular) return family.Count == 0 ? null : new(family[0], null, null, null);
        var italic = Choose(regular.Weight, isItalic: true);
        return new(regular, Bold(isItalic: false), italic, Bold(isItalic: true));

        // The one with the usual width, and then with the closest weight.
        InstalledFont? Choose(int weight, bool isItalic, int least = 0) => family.Where(f => f.IsItalic == isItalic && f.Weight >= least)
            .OrderBy(f => Math.Abs(f.Width - 5)).ThenBy(f => Math.Abs(f.Weight - weight)).ThenBy(f => f.Path, StringComparer.Ordinal).ThenBy(f => f.Index).FirstOrDefault();

        // A family such as "Segoe UI Semibold" is bold already and has no other style that is bolder.
        InstalledFont? Bold(bool isItalic) => Choose(700, isItalic, least: Math.Max(600, regular.Weight + 100));
    }

    private static List<InstalledFont> ReadFile(string path)
    {
        using var file = File.OpenHandle(path);
        var length = RandomAccess.GetLength(file);
        var start = Read(file, 0, 12, length);
        if (start.Tag(0) != "ttcf") return ReadFont(file, length, path, 0, 0) is { } single ? [single] : [];

        var count = Math.Min(Offset(Read(file, 8, 4, length), 0), MostFontsInFile);
        var places = Read(file, 12, 4 * count, length);
        var fonts = new List<InstalledFont>();
        for (var i = 0; i < count; i++)
            if (ReadFont(file, length, path, i, Offset(places, 4 * i)) is { } font) fonts.Add(font);
        return fonts;
    }

    private static InstalledFont? ReadFont(SafeFileHandle file, long length, string path, int index, int start)
    {
        var header = Read(file, start, 12, length);
        if (header.Tag(0) is not ("\0\u0001\0\0" or "OTTO" or "true")) return null;
        var count = Math.Min((int)header.U16(4), MostTables);
        var directory = Read(file, start + 12, 16 * count, length);
        FontData? names = null, metrics = null;
        for (var i = 0; i < count; i++)
        {
            var tag = directory.Tag(16 * i);
            if (tag is not ("name" or "OS/2")) continue;
            var table = Read(file, Offset(directory, 16 * i + 8), Math.Min(Offset(directory, 16 * i + 12), LargestTable), length);
            if (tag == "name") names = table;
            else metrics = table;
        }
        if (names is not { } all || FontNames.Find(all, FontNames.Family)?.Trim() is not { Length: > 0 } small) return null;
        var family = FontNames.Find(all, FontNames.LargeFamily)?.Trim() is { Length: > 0 } large ? large : small;
        if (metrics is not { } os2) return new(path, index, family, small, 400, 5, false);
        const int italic = 0x001, bold = 0x020, oblique = 0x200;
        var (weight, style) = ((int)os2.U16(4), os2.U16(62));
        if ((style & bold) != 0) weight = Math.Max(weight, 700);
        return new(path, index, family, small, weight, os2.U16(6), (style & (italic | oblique)) != 0);
    }

    private static int Offset(FontData data, int place) => data.U32(place) is <= int.MaxValue and var offset ? (int)offset : throw FontData.Damaged();

    private static FontData Read(SafeFileHandle file, long start, int count, long length)
    {
        if (start < 0 || count < 0 || start + count > length) throw FontData.Damaged();
        var buffer = new byte[count];
        for (var done = 0; done < count;)
        {
            var read = RandomAccess.Read(file, buffer.AsSpan(done), start + done);
            if (read == 0) throw FontData.Damaged();
            done += read;
        }
        return new(buffer);
    }
}
