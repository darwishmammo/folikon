namespace Folikon.EInvoice;

/// <summary>
/// The seller charges the buyer's card, or has charged it already (BG-18). For an invoice that was paid, set
/// <see cref="Invoice.Prepaid"/> to the whole amount.
/// </summary>
/// <param name="LastDigits">The last 4 to 6 digits of the card (BT-87). The whole number must never be on an invoice, so it is refused.</param>
public sealed record PaymentCard(string LastDigits)
{
    /// <summary>The shortest card numbers have 12 digits.</summary>
    private const int Fewest = 4, Most = 6, WholeNumber = 12;

    /// <summary>The last 4 to 6 digits of the card (BT-87). The whole number must never be on an invoice, so it is refused.</summary>
    public string LastDigits { get; init => field = Check(value); } = Check(LastDigits);

    /// <summary>Whose card it is (BT-88).</summary>
    public string? Holder { get; init => field = CheckHolder(value); }

    private static string? CheckHolder(string? value) => value?.Count(char.IsDigit) >= WholeNumber
        ? throw new ArgumentException("Holder has so many digits that it could be the whole number of a card, which must never be on an invoice. Give only the name.", nameof(Holder))
        : Given.Optional(value);

    private static string Check(string value)
    {
        var digits = Given.Text(value, nameof(LastDigits));
        // The message does not repeat what was given: it could be a whole number, and messages end up in log files.
        return digits.Length is >= Fewest and <= Most && digits.All(char.IsAsciiDigit)
            ? digits
            : throw new ArgumentException("Only the last 4 to 6 digits of a card can be on an invoice, such as \"1234\". Leave out all other digits, spaces and stars.", nameof(LastDigits));
    }
}
