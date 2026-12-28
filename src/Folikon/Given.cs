using System.Runtime.CompilerServices;

namespace Folikon;

/// <summary>Checks values when they are set, so that a null does not only show when the document is saved.</summary>
internal static class Given
{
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
