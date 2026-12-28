using System.Buffers;
using System.Text;
using System.Text.RegularExpressions;
using Folikon.Core.Objects;

namespace Folikon.Core.Documents;

/// <summary>What a document says about itself. PDF/UA requires the title and the language.</summary>
internal sealed partial record DocumentProperties
{
    public required string? Title { get; init; }

    /// <summary>A BCP 47 code such as "de-DE". Screen readers use it to choose a voice.</summary>
    public required string? Language { get; init; }

    /// <summary>Always given by the caller, so that the same input gives the same file.</summary>
    public required DateTimeOffset Created { get; init; }

    public string? Author { get; init; }
    public string? Subject { get; init; }
    public IReadOnlyList<string> Keywords { get; init; } = [];
    public IReadOnlyList<EmbeddedFile> Files { get; init; } = [];
    public IReadOnlyList<MetadataExtension> Extensions { get; init; } = [];

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Title))
            throw new DocumentException("The document has no title. Set one, for example doc.Title(\"Invoice 2026-001\").");
        if (string.IsNullOrWhiteSpace(Language))
            throw new DocumentException("The document has no language. Set one, for example doc.Culture(\"de-DE\").");
        if (!IsLanguageCode(Language)) throw WrongLanguage(Language);
        CheckCharacters("title", Title);
        CheckCharacters("author", Author ?? "");
        CheckCharacters("subject", Subject ?? "");
        foreach (var keyword in Keywords) CheckCharacters("keywords", keyword);
        CheckSize("document's title", Title);
        CheckSize("document's author", Author ?? "");
        CheckSize("document's subject", Subject ?? "");
        CheckSize("document's keywords", XmpMetadata.Join(Keywords));
        foreach (var file in Files) file.Validate();
        foreach (var extension in Extensions) extension.Validate();
        if (FindTwice(Files, f => f.Name, StringComparer.OrdinalIgnoreCase) is { } name)
            throw new DocumentException($"Two attachments have the name '{name}'. Give each its own name; capital and small letters count as equal.");
        if (FindTwice(Extensions, e => e.Prefix, StringComparer.Ordinal) is { } prefix)
            throw new DocumentException($"Two metadata schemas have the prefix '{prefix}'. Each needs its own.");
        if (FindTwice(Extensions, e => e.NamespaceUri, StringComparer.Ordinal) is { } uri)
            throw new DocumentException($"Two metadata schemas have the namespace '{uri}'. Put their properties into one.");
    }

    /// <summary>The key of the first item whose key an earlier item has as well.</summary>
    private static string? FindTwice<T>(IEnumerable<T> items, Func<T, string> key, StringComparer comparer)
    {
        var known = new HashSet<string>(comparer);
        return items.Select(key).FirstOrDefault(k => !known.Add(k));
    }

    public static bool IsLanguageCode(string text) => LanguageCode().IsMatch(text);

    public static DocumentException WrongLanguage(string text) =>
        new($"'{text}' is not a language code. Use a code such as \"de\" or \"de-DE\", with a hyphen between language and country.");

    public static void CheckSize(string what, string value)
    {
        if (PdfString.SizeOf(value) > PdfString.MaxSize)
            throw new DocumentException($"The {what} is too long: {value.Length} characters. The archiving standard allows 32,767 bytes, which is about 16,000 characters if some of them are not plain ASCII. Use a shorter text.");
    }

    public static void CheckCharacters(string property, string value)
    {
        for (var i = 0; i < value.Length;)
        {
            var isValid = Rune.DecodeFromUtf16(value.AsSpan(i), out var rune, out var length) == OperationStatus.Done;
            if (!isValid || Rune.IsControl(rune) || rune.Value is 0xFFFE or 0xFFFF)
                throw new DocumentException($"The document's {property} contains the character U+{(int)value[i]:X4} at position {i}, which metadata cannot hold. Remove it; line breaks are not allowed either.");
            i += length;
        }
    }

    [GeneratedRegex("^[A-Za-z]{2,3}(-[A-Za-z]{4})?(-([A-Za-z]{2}|[0-9]{3}))?(-([A-Za-z0-9]{5,8}|[0-9][A-Za-z0-9]{3}))*\\z", RegexOptions.CultureInvariant)]
    private static partial Regex LanguageCode();
}
