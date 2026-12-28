namespace Folikon.EInvoice;

/// <summary>Something that is wrong with an invoice, or that should be looked at.</summary>
public sealed record InvoiceProblem
{
    internal InvoiceProblem(string code, string message, bool isWarning = false) => (Code, Message, IsWarning) = (code, message, isWarning);

    /// <summary>The number of the rule in EN 16931, such as "BR-CO-25", or a code of Folikon that starts with "FOL".</summary>
    public string Code { get; }

    /// <summary>What is wrong, where, and how to fix it.</summary>
    public string Message { get; }

    /// <summary>True if the invoice can be written anyway.</summary>
    public bool IsWarning { get; }

    /// <summary>The code and the message.</summary>
    public override string ToString() => $"{Code}: {Message}";
}

/// <summary>An invoice cannot be written, because something is missing or wrong. The message lists everything that has to change.</summary>
public sealed class InvoiceException : FolikonException
{
    internal InvoiceException(params IReadOnlyList<InvoiceProblem> problems) : base(string.Join("\n", problems)) => Problems = Array.AsReadOnly([.. problems]);

    /// <summary>What is wrong.</summary>
    public IReadOnlyList<InvoiceProblem> Problems { get; }
}
