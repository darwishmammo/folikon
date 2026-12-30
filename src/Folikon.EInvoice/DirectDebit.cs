namespace Folikon.EInvoice;

/// <summary>
/// The seller collects the money from the buyer's account (BG-19). The buyer has nothing to transfer, and the invoice says so.
/// </summary>
/// <param name="MandateReference">The reference of the mandate, exactly as the buyer signed it (BT-89).</param>
/// <param name="CreditorId">Your SEPA creditor identifier, such as "DE98ZZZ09999999999" (BT-90). Spaces do not matter.</param>
public sealed record DirectDebit(string MandateReference, string CreditorId)
{
    /// <summary>The reference of the mandate, exactly as the buyer signed it (BT-89).</summary>
    public string MandateReference { get; init => field = Given.Text(value); } = Given.Text(MandateReference);

    /// <summary>Your SEPA creditor identifier, such as "DE98ZZZ09999999999" (BT-90). Spaces do not matter.</summary>
    public string CreditorId { get; init => field = Given.Code(value); } = Given.Code(CreditorId);

    /// <summary>The buyer's account, from which you collect the money (BT-91). An XRechnung needs it. In a PDF, everybody can read it on the page.</summary>
    public string? Iban { get; init => field = Given.OptionalCode(value); }
}
