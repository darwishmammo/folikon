namespace Folikon.EInvoice;

/// <summary>How a line of an invoice is taxed.</summary>
public sealed record Vat
{
    private Vat(string category, decimal rate, string? reason = null, string? reasonCode = null) =>
        (Category, Rate, Reason, ReasonCode) = (category, rate, reason, reasonCode);

    /// <summary>
    /// A rate of 0 % that a country has for certain things, such as Germany for photovoltaic systems on homes (§ 12 (3) UStG).
    /// This is not the same as <see cref="Exempt"/>, which is for things that are not taxed. France has no such rate.
    /// </summary>
    public static Vat Zero { get; } = new("Z", 0);

    /// <summary>The buyer pays the VAT instead of the seller, for example for services to a company in another EU country.</summary>
    public static Vat ReverseCharge { get; } = new("AE", 0, reasonCode: "VATEX-EU-AE");

    /// <summary>Goods that are sent to a company in another EU country.</summary>
    public static Vat IntraEuSupply { get; } = new("K", 0, reasonCode: "VATEX-EU-IC");

    /// <summary>Goods that are sent to a country outside the EU.</summary>
    public static Vat Export { get; } = new("G", 0, reasonCode: "VATEX-EU-G");

    /// <summary>The code of the category in UNTDID 5305: S, Z, AE, K, G, E or O (BT-151).</summary>
    public string Category { get; }

    /// <summary>The rate as a fraction, such as 0.19 (BT-152).</summary>
    public decimal Rate { get; }

    /// <summary>
    /// Why no VAT is charged, as it was given (BT-120). It is null for reverse charge, supplies within the EU and
    /// exports, for which Folikon writes the usual text in the language of the invoice.
    /// </summary>
    public string? Reason { get; }

    /// <summary>The code for the reason from the VATEX list, if there is one (BT-121).</summary>
    public string? ReasonCode { get; }

    /// <summary>VAT at the usual or a reduced rate.</summary>
    /// <param name="rate">The rate as a fraction: 0.19 for 19 %.</param>
    public static Vat Standard(decimal rate) => rate is > 0 and <= 1
        ? new("S", rate)
        : throw new ArgumentOutOfRangeException(nameof(rate), rate, "The rate is a fraction above 0 and at most 1: write 0.19m for 19 %. For 0 %, use Vat.Zero, Vat.Exempt or one of the others.");

    /// <summary>No VAT because the law says so, for example for small businesses, insurance or medical treatment.</summary>
    /// <param name="reason">The reason, which appears on the invoice, such as "Kein Ausweis von Umsatzsteuer, da Kleinunternehmer gemäß § 19 UStG".</param>
    /// <param name="code">The code from the VATEX list, if there is one, such as "VATEX-FR-FRANCHISE".</param>
    public static Vat Exempt(string reason, string? code = null) => new("E", 0, Given.Text(reason, nameof(reason)), Given.OptionalCode(code));

    /// <summary>
    /// Something that the VAT law of the seller's country does not cover at all. Such an invoice must not contain
    /// VAT IDs or lines with other VAT.
    /// </summary>
    /// <param name="reason">The reason, which appears on the invoice.</param>
    /// <param name="code">The code from the VATEX list. Without it, it is the general one.</param>
    public static Vat OutsideScope(string reason, string? code = null) => new("O", 0, Given.Text(reason, nameof(reason)), Given.OptionalCode(code) ?? "VATEX-EU-O");
}
