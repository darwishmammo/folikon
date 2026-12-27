using System.Collections.Frozen;

namespace Folikon.EInvoice.Design;

/// <summary>What countries are called in the languages that Folikon has texts for.</summary>
internal static partial class CountryNames
{
    private static readonly FrozenDictionary<string, string> German = Split(De), French = Split(Fr), English = Split(En);

    /// <param name="country">A code from ISO 3166-1.</param>
    /// <param name="language">"de", "fr" or "en".</param>
    public static string Get(string country, string language) => (language switch { "de" => German, "fr" => French, _ => English })[country];

    private static FrozenDictionary<string, string> Split(string names) => names.Split('|').ToFrozenDictionary(n => n[..2], n => n[3..], StringComparer.Ordinal);
}
