using System.Text.RegularExpressions;

namespace Folikon.EInvoice.Checks;

/// <summary>
/// The "Leitweg-ID" of a German authority, by its specification 2.0.2: the number of the place with 2, 3, 5, 8, 9 or 12 digits,
/// a part that the authority chooses, and two check digits. Capital letters make no difference.
/// </summary>
internal static partial class LeitwegId
{
    /// <summary>Whether it begins with the number of a German state or of the federation, so that it is probably meant as one.</summary>
    public static bool LooksLikeOne(string text) => HasForm(text) && Beginning().IsMatch(text);

    /// <summary>Whether it has the right form, but perhaps wrong check digits.</summary>
    public static bool HasForm(string text) => Form().IsMatch(text);

    /// <summary>Whether it has the right form and the right check digits.</summary>
    public static bool IsValid(string text) => HasForm(text) && CheckDigits.Mod97(text.Replace("-", "", StringComparison.Ordinal).ToUpperInvariant()) == 1;

    [GeneratedRegex(@"^([0-9]{2}|[0-9]{3}|[0-9]{5}|[0-9]{8}|[0-9]{9}|[0-9]{12})(-[A-Za-z0-9]{1,30})?-[0-9]{2}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Form();

    [GeneratedRegex("^(0[1-9]|1[0-6]|99)", RegexOptions.CultureInvariant)]
    private static partial Regex Beginning();
}
