namespace Folikon.EInvoice;

/// <summary>Numbers that help the buyer to find what the invoice is about.</summary>
public sealed record References
{
    /// <summary>What the buyer asked to be stated, such as a cost centre or the "Leitweg-ID" of a German authority (BT-10).</summary>
    public string? Buyer { get; init => field = Given.Optional(value); }

    /// <summary>The number of the buyer's order (BT-13).</summary>
    public string? Order { get; init => field = Given.Optional(value); }

    /// <summary>The seller's own number for the order (BT-14).</summary>
    public string? SalesOrder { get; init => field = Given.Optional(value); }

    /// <summary>The number of a contract (BT-12).</summary>
    public string? Contract { get; init => field = Given.Optional(value); }

    /// <summary>The number or name of a project (BT-11).</summary>
    public string? Project { get; init => field = Given.Optional(value); }

    /// <summary>The number of the delivery note (BT-16).</summary>
    public string? DeliveryNote { get; init => field = Given.Optional(value); }
}

/// <summary>An invoice that this one corrects, credits or follows (BG-3).</summary>
/// <param name="Number">Its number (BT-25).</param>
/// <param name="Date">Its date (BT-26).</param>
public sealed record PrecedingInvoice(string Number, DateOnly? Date = null)
{
    /// <summary>Its number (BT-25).</summary>
    public string Number { get; init => field = Given.Text(value); } = Given.Text(Number);
}

/// <summary>A text on the invoice (BG-1).</summary>
/// <param name="Text">The text (BT-22).</param>
/// <param name="Subject">What it is about, as a code from UNTDID 4451 such as "REG", if a program should know (BT-21).</param>
public sealed record InvoiceNote(string Text, string? Subject = null)
{
    /// <summary>The text (BT-22).</summary>
    public string Text { get; init => field = Given.Text(value); } = Given.Text(Text);

    /// <summary>What it is about, as a code from UNTDID 4451 such as "REG", if a program should know (BT-21).</summary>
    public string? Subject { get; init => field = Given.OptionalCode(value); } = Given.OptionalCode(Subject);
}

/// <summary>A period in which something was delivered or used. One of the dates is enough.</summary>
/// <param name="From">The first day.</param>
/// <param name="To">The last day.</param>
public sealed record Period(DateOnly? From, DateOnly? To);
