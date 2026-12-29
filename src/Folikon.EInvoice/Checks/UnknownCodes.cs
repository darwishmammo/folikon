using System.Collections.Frozen;

namespace Folikon.EInvoice.Checks;

/// <summary>
/// Codes that the European standard allows, but that the validator for XRechnung of 31 August 2026 does not know yet. It refuses
/// invoices with them.
/// </summary>
internal static class UnknownCodes
{
    public static FrozenSet<string> Currencies { get; } = Set("STN");
    public static FrozenSet<string> CompanySchemes { get; } = Set("0249", "0250", "0251");
    public static FrozenSet<string> Countries { get; } = Set("SS");
    public static FrozenSet<string> Exemptions { get; } = Set(
        "VATEX-ES-IGIC11", "VATEX-ES-IGIC12", "VATEX-ES-IGIC13", "VATEX-ES-IGIC1TR", "VATEX-ES-IGIC25", "VATEX-ES-IGIC47", "VATEX-ES-IGIC90", "VATEX-ES-IPSI7", "VATEX-ES-IPSI8", "VATEX-ES-IVA140BIS", "VATEX-ES-IVA20", "VATEX-ES-IVA21", "VATEX-ES-IVA22", "VATEX-ES-IVA23/24", "VATEX-ES-IVA25", "VATEX-ES-N1", "VATEX-ES-N2", "VATEX-ES-OTROS");
    public static FrozenSet<string> AddressSchemes { get; } = Set("9960");

    private static FrozenSet<string> Set(params ReadOnlySpan<string> codes) => FrozenSet.Create(StringComparer.Ordinal, codes);
}
