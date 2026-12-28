using System.Text.RegularExpressions;

namespace Folikon.Core.Documents;

/// <summary>A file inside the PDF that belongs to the whole document.</summary>
/// <param name="Name">The file name, which readers use when they save it.</param>
/// <param name="Content">The file.</param>
/// <param name="MediaType">Its type, such as "text/xml".</param>
/// <param name="Description">What it is, for people.</param>
/// <param name="Relationship">What it has to do with the document, by the names in ISO 19005-3.</param>
internal sealed partial record EmbeddedFile(string Name, ReadOnlyMemory<byte> Content, string MediaType, string Description, string Relationship)
{
    /// <summary>Characters that some operating system does not allow in file names.</summary>
    private const string Forbidden = "/\\:*?\"<>|";

    /// <summary>PDF/A allows no longer names in a file, and the media type is written as one.</summary>
    private const int LongestType = 127;

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Name) || Name.Any(c => char.IsControl(c) || Forbidden.Contains(c)))
            throw new DocumentException($"An attachment cannot have the name '{string.Concat(Name.Select(c => char.IsControl(c) ? ' ' : c))}'. Use a file name without a folder, such as \"data.xml\", and without these characters: {Forbidden}");
        DocumentProperties.CheckSize("name of an attachment", Name);
        if (!Type().IsMatch(MediaType))
            throw new DocumentException($"The attachment '{Name}' has the type '{MediaType}'. Use a media type with two parts, such as \"text/xml\" or \"application/pdf\".");
        if (MediaType.Length > LongestType)
            throw new DocumentException($"The media type of the attachment '{Name}' has {MediaType.Length} characters. The archiving standard allows {LongestType}. Use a shorter one, such as \"application/octet-stream\".");
        if (string.IsNullOrWhiteSpace(Description))
            throw new DocumentException($"The attachment '{Name}' has no description. Say in a few words what it is, such as \"Terms of delivery\".");
        DocumentProperties.CheckCharacters($"attachment '{Name}'", Description);
        DocumentProperties.CheckSize($"description of the attachment '{Name}'", Description);
    }

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9!#$&^_.+\-]*/[A-Za-z0-9][A-Za-z0-9!#$&^_.+\-]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex Type();
}

/// <summary>Metadata that another standard asks for. PDF/A needs a description of it inside the document.</summary>
internal sealed partial record MetadataExtension(string Name, string NamespaceUri, string Prefix, IReadOnlyList<MetadataValue> Values)
{
    /// <summary>The prefixes that Folikon writes itself, and those that XML reserves.</summary>
    private static readonly string[] Reserved = ["dc", "pdf", "pdfaExtension", "pdfaid", "pdfaProperty", "pdfaSchema", "pdfuaid", "rdf", "x", "xmp"];

    /// <summary>What these prefixes stand for. The same properties twice, or described in another way, would break PDF/A.</summary>
    private static readonly string[] ReservedNamespaces =
    [
        "http://purl.org/dc/elements/1.1/", "http://ns.adobe.com/pdf/1.3/", "http://www.aiim.org/pdfa/ns/extension/", "http://www.aiim.org/pdfa/ns/id/", "http://www.aiim.org/pdfa/ns/property#",
        "http://www.aiim.org/pdfa/ns/schema#", "http://www.aiim.org/pdfua/ns/id/", "http://www.w3.org/1999/02/22-rdf-syntax-ns#", "adobe:ns:meta/", "http://ns.adobe.com/xap/1.0/",
        "http://www.w3.org/XML/1998/namespace", "http://www.w3.org/2000/xmlns/",
    ];

    public void Validate()
    {
        if (!IsXmlName(Prefix) || Reserved.Contains(Prefix, StringComparer.Ordinal) || Prefix.StartsWith("xml", StringComparison.OrdinalIgnoreCase))
            throw new DocumentException($"The metadata schema '{Name}' cannot have the prefix '{Prefix}'. Use letters and digits, starting with a letter, and none of these: {string.Join(", ", Reserved)}, xml.");
        DocumentProperties.CheckCharacters("metadata", Name);
        DocumentProperties.CheckCharacters("metadata", NamespaceUri);
        if (string.IsNullOrWhiteSpace(NamespaceUri) || ReservedNamespaces.Contains(NamespaceUri, StringComparer.Ordinal))
            throw new DocumentException($"The metadata schema '{Name}' cannot have the namespace '{NamespaceUri}'. Use the one of the standard that asks for these metadata. Those of PDF, PDF/A and XML itself are not possible.");
        if (Values.Count == 0) throw new DocumentException($"The metadata schema '{Name}' has no properties. Add at least one, or leave the schema out.");
        if (Values.GroupBy(v => v.Name, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1) is { Key: var twice })
            throw new DocumentException($"The metadata schema '{Name}' has two properties with the name '{twice}'. Each can only have one value.");
        foreach (var value in Values)
        {
            if (!IsXmlName(value.Name)) throw new DocumentException($"The metadata schema '{Name}' has a property with the name '{value.Name}'. Use letters and digits, starting with a letter.");
            DocumentProperties.CheckCharacters("metadata", value.Value);
            DocumentProperties.CheckCharacters("metadata", value.Description);
        }
    }

    private static bool IsXmlName(string text) => XmlName().IsMatch(text);

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_\-]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex XmlName();
}

/// <summary>One property of a <see cref="MetadataExtension"/>.</summary>
internal sealed record MetadataValue(string Name, string Value, string Description);
