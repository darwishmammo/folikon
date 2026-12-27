namespace Folikon.EInvoice;

/// <summary>Something that is wrong with an invoice, or that should be looked at.</summary>
/// <param name="Code">The number of the rule in EN 16931, such as "BR-CO-25", or a code of Folikon that starts with "FOL".</param>
/// <param name="Message">What is wrong, where, and how to fix it.</param>
/// <param name="IsWarning">True if the invoice can be written anyway.</param>
public sealed record InvoiceProblem(string Code, string Message, bool IsWarning = false)
{
    /// <summary>The code and the message.</summary>
    public override string ToString() => $"{Code}: {Message}";
}

/// <summary>An invoice cannot be written, because something is missing or wrong. The message lists everything that has to change.</summary>
public sealed class InvoiceException : FolikonException
{
    /// <summary>Creates an error.</summary>
    /// <param name="problems">What is wrong.</param>
    public InvoiceException(params IReadOnlyList<InvoiceProblem> problems) : base(string.Join("\n", problems)) => Problems = Array.AsReadOnly([.. problems]);

    /// <summary>What is wrong.</summary>
    public IReadOnlyList<InvoiceProblem> Problems { get; }
}
