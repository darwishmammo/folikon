using System.Collections.Frozen;

namespace Folikon.EInvoice.Xml;

/// <summary>The codes that the standard allows.</summary>
internal static partial class CodeLists
{
    public static FrozenSet<string> Countries { get; } = Split(CountriesText);
    public static FrozenSet<string> Currencies { get; } = Split(CurrenciesText);
    public static FrozenSet<string> Units { get; } = Split(UnitsText);
    public static FrozenSet<string> AddressSchemes { get; } = Split(AddressSchemesText);
    public static FrozenSet<string> CompanySchemes { get; } = Split(CompanySchemesText);
    public static FrozenSet<string> Exemptions { get; } = Split(ExemptionsText);
    public static FrozenSet<string> NoteSubjects { get; } = Split(NoteSubjectsText);

    public static bool IsCountry(string code) => Countries.Contains(code);
    public static bool IsCurrency(string code) => Currencies.Contains(code);
    public static bool IsUnit(string code) => Units.Contains(code);
    public static bool IsAddressScheme(string code) => AddressSchemes.Contains(code);
    public static bool IsCompanyScheme(string code) => CompanySchemes.Contains(code);
    public static bool IsExemption(string code) => Exemptions.Contains(code);
    public static bool IsNoteSubject(string code) => NoteSubjects.Contains(code);

    private static FrozenSet<string> Split(string codes) => codes.Split('|').ToFrozenSet(StringComparer.Ordinal);
}
