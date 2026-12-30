namespace Folikon.EInvoice;

/// <summary>Saves files in the same way as a PDF is saved.</summary>
internal static class SafeFile
{
    /// <summary>Writes a new file, and replaces an old one only when the new one is complete.</summary>
    /// <param name="path">The file.</param>
    /// <param name="write">Writes the content.</param>
    public static void Write(string path, Action<Stream> write)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var full = Path.GetFullPath(path);
        var folder = Path.GetDirectoryName(full) ?? throw new ArgumentException($"'{path}' is not a file name. Add one, such as \"invoice.xml\".", nameof(path));
        if (!Directory.Exists(folder)) throw new DirectoryNotFoundException($"The folder '{folder}' does not exist. Create it before saving the invoice, for example with Directory.CreateDirectory.");
        // In the same folder, because only then can it replace the old one in a single step.
        var temporary = Path.Combine(folder, $".{Path.GetFileName(full)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var file = File.Create(temporary)) write(file);
            File.Move(temporary, full, overwrite: true);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }
}
