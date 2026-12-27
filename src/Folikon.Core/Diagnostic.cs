namespace Folikon.Core;

/// <summary>Something the developer should know about, although the document could still be created.</summary>
/// <param name="Code">A stable code such as FOL001 that programs can check for.</param>
/// <param name="Message">What happened, where, and how to fix it.</param>
internal sealed record Diagnostic(string Code, string Message);
