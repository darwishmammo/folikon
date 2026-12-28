namespace Folikon;

/// <summary>Something the developer should know about, although the document could still be created.</summary>
public sealed record Diagnostic
{
    internal Diagnostic(string code, string message) => (Code, Message) = (code, message);

    /// <summary>A stable code such as FOL001 that programs can check for.</summary>
    public string Code { get; }

    /// <summary>What happened, where, and how to fix it.</summary>
    public string Message { get; internal init; }

    /// <summary>The code and the message.</summary>
    public override string ToString() => $"{Code}: {Message}";
}
