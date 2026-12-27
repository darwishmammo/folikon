namespace Folikon;

/// <summary>The size of a page.</summary>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
public sealed record PageSize(Length Width, Length Height)
{
    /// <summary>297 × 420 mm.</summary>
    public static PageSize A3 { get; } = new(841.89, 1190.55);

    /// <summary>210 × 297 mm, the usual size in Europe.</summary>
    public static PageSize A4 { get; } = new(595.28, 841.89);

    /// <summary>148 × 210 mm.</summary>
    public static PageSize A5 { get; } = new(419.53, 595.28);

    /// <summary>8.5 × 11 inches, the usual size in North America.</summary>
    public static PageSize Letter { get; } = new(612, 792);

    /// <summary>The same size with the longer side at the top.</summary>
    public PageSize Landscape() => Width.Points >= Height.Points ? this : new(Height, Width);
}
