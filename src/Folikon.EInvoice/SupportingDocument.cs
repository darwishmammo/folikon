namespace Folikon.EInvoice;

/// <summary>
/// A file that proves what an invoice says, such as a timesheet (BG-24). It is part of the data, so the buyer's software receives
/// it together with the invoice.
/// </summary>
public sealed class SupportingDocument
{
    /// <summary>Characters that some operating system does not allow in file names. A PDF refuses the same ones.</summary>
    private const string Forbidden = "/\\:*?\"<>|";

    /// <summary>Windows, macOS and Linux all have this limit.</summary>
    private const int LongestName = 255;

    /// <summary>The types that the standard allows, by the usual endings of their files.</summary>
    private static readonly Dictionary<string, string> MediaTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = "application/pdf", [".png"] = "image/png", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".csv"] = "text/csv",
        [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", [".ods"] = "application/vnd.oasis.opendocument.spreadsheet",
    };

    /// <summary>Describes a document.</summary>
    /// <param name="fileName">The file name (BT-122). Its ending says what kind of file it is: PDF, PNG, JPEG, CSV, XLSX or ODS. Others are not allowed.</param>
    /// <param name="content">The content of the file (BT-125).</param>
    /// <param name="description">What it is, in a few words (BT-123).</param>
    public SupportingDocument(string fileName, byte[] content, string? description = null)
    {
        FileName = Given.Text(fileName, nameof(fileName));
        ArgumentNullException.ThrowIfNull(content);
        if (FileName.Any(c => char.IsControl(c) || Forbidden.Contains(c)))
            throw new ArgumentException($"'{string.Concat(FileName.Select(c => char.IsControl(c) ? ' ' : c))}' cannot be the name of a supporting document. Use a file name without a folder, such as \"timesheet.pdf\", and without these characters: {Forbidden}", nameof(fileName));
        if (Path.GetFileNameWithoutExtension(FileName).Length == 0 || !MediaTypes.TryGetValue(Path.GetExtension(FileName), out var type))
            throw new ArgumentException($"'{FileName}' cannot be a supporting document. The standard allows PDF, PNG, JPEG, CSV, XLSX and ODS, and the ending of the name says which one it is. Save it as PDF, for example.", nameof(fileName));
        if (FileName.Length > LongestName) throw new ArgumentException($"The name of the supporting document '{FileName[..20]}…' has {FileName.Length} characters. No system can save a file with more than {LongestName}. Use a shorter name, and the description for the rest.", nameof(fileName));
        if (content.Length == 0) throw new ArgumentException($"The supporting document '{FileName}' is empty.", nameof(content));
        (MediaType, Content, Description) = (type, [.. content], Given.Optional(description));
    }

    /// <summary>The file name.</summary>
    public string FileName { get; }

    /// <summary>What it is, or null.</summary>
    public string? Description { get; }

    internal string MediaType { get; }

    internal byte[] Content { get; }

    /// <summary>Reads a document from a file, right away.</summary>
    /// <param name="path">The file. Its name is also the name of the document.</param>
    /// <param name="description">What it is, in a few words.</param>
    public static SupportingDocument FromFile(string path, string? description = null) => new(Path.GetFileName(path), File.ReadAllBytes(path), description);
}
