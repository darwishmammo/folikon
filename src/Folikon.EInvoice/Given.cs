using System.Runtime.CompilerServices;

namespace Folikon.EInvoice;

/// <summary>Tidies values when they are set, so that nothing else has to think about empty texts and lists that change.</summary>
internal static class Given
{
    /// <summary>A text without spaces around it, or null if nothing is left.</summary>
    public static string? Optional(string? text) => string.IsNullOrWhiteSpace(text) ? null : Tidy(text);

    /// <summary>A text without spaces around it. It can be empty, which the checks of the invoice report.</summary>
    public static string Text(string text, [CallerMemberName] string name = "")
    {
        ArgumentNullException.ThrowIfNull(text, name);
        return Tidy(text);
    }

    private static string Tidy(string text) => text.Trim().Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    /// <summary>A code in capital letters. People like to write long ones in groups, such as an IBAN.</summary>
    public static string? OptionalCode(string? code) => string.IsNullOrWhiteSpace(code) ? null : Code(code);

    /// <inheritdoc cref="OptionalCode"/>
    public static string Code(string code, [CallerMemberName] string name = "")
    {
        ArgumentNullException.ThrowIfNull(code, name);
        return string.Concat(code.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();
    }

    public static T NotNull<T>(T value, [CallerMemberName] string name = "") where T : class
    {
        ArgumentNullException.ThrowIfNull(value, name);
        return value;
    }

    /// <summary>A copy that nobody can change.</summary>
    public static IReadOnlyList<T> List<T>(IReadOnlyList<T> items, [CallerMemberName] string name = "") where T : class
    {
        ArgumentNullException.ThrowIfNull(items, name);
        for (var i = 0; i < items.Count; i++) ArgumentNullException.ThrowIfNull(items[i], $"{name}[{i}]");
        return Array.AsReadOnly([.. items]);
    }
}
