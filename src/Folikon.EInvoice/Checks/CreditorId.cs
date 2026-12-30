using System.Text.RegularExpressions;

namespace Folikon.EInvoice.Checks;

/// <summary>
/// The number that a company needs for SEPA direct debits: a country, two check digits, three characters for the company's own use, and
/// a number of the country. Spaces are already removed, and all letters are capital ones.
/// </summary>
internal static partial class CreditorId
{
    /// <summary>Whether it has the right form, but perhaps wrong check digits.</summary>
    public static bool HasForm(string id) => Form().IsMatch(id);

    /// <summary>Whether the check digits are right, which are calculated as for an IBAN. The three characters in the middle do not count.</summary>
    /// <param name="id">A number with the right form.</param>
    public static bool HasRightCheckDigits(string id) => CheckDigits.Mod97(id[7..] + id[..4]) == 1;

    [GeneratedRegex(@"^[A-Z]{2}[0-9]{2}[A-Z0-9]{4,31}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Form();
}
