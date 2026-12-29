namespace Folikon.EInvoice;

/// <summary>A company or person on an invoice.</summary>
public abstract record Party
{
    private protected Party() { }

    /// <summary>The official name (BT-27, BT-44).</summary>
    public required string Name { get; init => field = Given.Text(value); }

    /// <summary>The address (BG-5, BG-8).</summary>
    public required Address Address { get; init => field = Given.NotNull(value); }

    /// <summary>The VAT identification number with the country in front, such as "DE123456789" (BT-31, BT-48).</summary>
    public string? VatId { get; init => field = Given.OptionalCode(value); }

    /// <summary>The number in an official register of companies, such as the French SIREN (BT-30, BT-47).</summary>
    public CompanyId? CompanyId { get; init; }

    /// <summary>The number under which the other side knows this one: for the buyer, the customer number (BT-29, BT-46).</summary>
    public string? Number { get; init => field = Given.Optional(value); }

    /// <summary>Where electronic invoices and answers to them are sent (BT-34, BT-49). It does not appear on the page.</summary>
    public ElectronicAddress? ElectronicAddress { get; init; }

    /// <summary>Whom to ask, or a department (BT-41, BT-56).</summary>
    public string? ContactName { get; init => field = Given.Optional(value); }

    /// <summary>The phone number (BT-42, BT-57).</summary>
    public string? Phone { get; init => field = Given.Optional(value); }

    /// <summary>The e-mail address (BT-43, BT-58).</summary>
    public string? Email { get; init => field = Given.Optional(value); }
}

/// <summary>Who sends the invoice (BG-4).</summary>
public sealed record Seller : Party
{
    /// <summary>The tax number for the seller's own country, such as the German Steuernummer (BT-32).</summary>
    public string? TaxNumber { get; init => field = Given.Optional(value); }

    /// <summary>What the law asks companies to state, such as managing directors and the register of companies (BT-33).</summary>
    public string? LegalInformation { get; init => field = Given.Optional(value); }
}

/// <summary>Who receives the invoice (BG-7).</summary>
public sealed record Buyer : Party;

/// <summary>An address.</summary>
/// <param name="Line1">Usually street and number.</param>
/// <param name="PostalCode">The postal code, or an empty text if the country has none.</param>
/// <param name="City">The city.</param>
/// <param name="Country">The country with two letters from ISO 3166-1, such as "DE".</param>
public sealed record Address(string Line1, string PostalCode, string City, string Country)
{
    /// <summary>Usually street and number.</summary>
    public string Line1 { get; init => field = Given.Text(value); } = Given.Text(Line1);

    /// <summary>A second line, such as the building.</summary>
    public string? Line2 { get; init => field = Given.Optional(value); }

    /// <summary>A third line.</summary>
    public string? Line3 { get; init => field = Given.Optional(value); }

    /// <summary>The postal code, or an empty text if the country has none.</summary>
    public string PostalCode { get; init => field = Given.Text(value); } = Given.Text(PostalCode);

    /// <summary>The city.</summary>
    public string City { get; init => field = Given.Text(value); } = Given.Text(City);

    /// <summary>The state or province, where addresses need it.</summary>
    public string? Region { get; init => field = Given.Optional(value); }

    /// <summary>The country with two letters from ISO 3166-1, such as "DE".</summary>
    public string Country { get; init => field = Given.Code(value); } = Given.Code(Country);
}

/// <summary>A number in an official register of companies.</summary>
/// <param name="Value">The number.</param>
/// <param name="Scheme">Which register it is, as a code from ISO/IEC 6523, or null if the register has none.</param>
public sealed record CompanyId(string Value, string? Scheme = null)
{
    internal const string SirenScheme = "0002";

    /// <summary>The number.</summary>
    public string Value { get; init => field = Given.Text(value); } = Given.Text(Value);

    /// <summary>Which register it is, as a code from ISO/IEC 6523, or null if the register has none.</summary>
    public string? Scheme { get; init => field = Given.OptionalCode(value); } = Given.OptionalCode(Scheme);

    /// <summary>The number of a French company.</summary>
    /// <param name="value">Nine digits. Spaces do not matter.</param>
    public static CompanyId Siren(string value) => new(Given.Code(value, nameof(value)), SirenScheme);
}

/// <summary>An address for electronic invoices.</summary>
/// <param name="Value">The address.</param>
/// <param name="Scheme">What kind of address it is, as a code from the list of Electronic Address Schemes.</param>
public sealed record ElectronicAddress(string Value, string Scheme)
{
    internal const string FrenchScheme = "0225", LeitwegScheme = "0204";

    /// <summary>The address.</summary>
    public string Value { get; init => field = Given.Text(value); } = Given.Text(Value);

    /// <summary>What kind of address it is, as a code from the list of Electronic Address Schemes.</summary>
    public string Scheme { get; init => field = Given.Code(value); } = Given.Code(Scheme);

    /// <summary>An e-mail address.</summary>
    /// <param name="address">The address.</param>
    public static ElectronicAddress Email(string address) => new(Given.Text(address, nameof(address)), "EM");

    /// <summary>A "Leitweg-ID", the number under which a German authority receives invoices.</summary>
    /// <param name="id">The number that the authority gave you, such as "04011000-1234512345-06".</param>
    public static ElectronicAddress LeitwegId(string id) => new(Given.Text(id, nameof(id)), LeitwegScheme);

    /// <summary>An address in the French directory of companies.</summary>
    /// <param name="address">The SIREN, or a longer address that starts with it.</param>
    public static ElectronicAddress French(string address)
    {
        ArgumentNullException.ThrowIfNull(address);
        // Capital and small letters stay as they are, because the directory may tell them apart.
        return new(string.Concat(address.Where(c => !char.IsWhiteSpace(c))), FrenchScheme);
    }
}

/// <summary>Where goods were sent to, if that is not the buyer's address (BG-13).</summary>
/// <param name="Address">The address.</param>
public sealed record DeliveryPlace(Address Address)
{
    /// <summary>The address (BG-15).</summary>
    public Address Address { get; init => field = Given.NotNull(value); } = Given.NotNull(Address);

    /// <summary>Who received them (BT-70).</summary>
    public string? Name { get; init => field = Given.Optional(value); }
}
