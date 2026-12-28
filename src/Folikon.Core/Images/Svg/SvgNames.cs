using System.Collections.Frozen;

namespace Folikon.Core.Images.Svg;

/// <summary>The attributes and properties that mean something to Folikon. All others are not even kept, so no element can have thousands of them.</summary>
internal static class SvgNames
{
    private static readonly FrozenSet<string> Known = """
        alignment-baseline background background-color baseline-shift class clip-path clip-rule clipPathUnits color color-interpolation cx cy d display
        dominant-baseline dx dy fill fill-opacity fill-rule filter font font-family font-size font-style font-weight fr fx fy gradientTransform gradientUnits
        height href id lengthAdjust letter-spacing marker marker-end marker-mid marker-start mask mix-blend-mode offset opacity overflow paint-order
        pathLength points preserveAspectRatio r requiredExtensions rotate rx ry spreadMethod stop-color stop-opacity stroke stroke-dasharray
        stroke-dashoffset stroke-linecap stroke-linejoin stroke-miterlimit stroke-opacity stroke-width style systemLanguage text-anchor text-decoration
        textLength transform transform-origin type vector-effect viewBox visibility white-space width word-spacing writing-mode x x1 x2 xml:space y y1 y2
        """.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToFrozenSet(StringComparer.Ordinal);

    private static readonly FrozenSet<string>.AlternateLookup<ReadOnlySpan<char>> KnownBySpan = Known.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>The name, or null if it is not known.</summary>
    public static string? Find(ReadOnlySpan<char> name) => KnownBySpan.TryGetValue(name, out var known) ? known : null;

    /// <summary>The same for a name in a style sheet, where capital letters do not matter.</summary>
    public static string? FindProperty(ReadOnlySpan<char> name)
    {
        Span<char> lower = stackalloc char[32];
        return name.Length <= lower.Length ? Find(lower[..name.ToLowerInvariant(lower)]) : null;
    }
}
