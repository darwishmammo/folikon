using Folikon.Layout.Columns;

namespace Folikon;

/// <summary>How wide a column of a table is.</summary>
public sealed class ColumnSize
{
    private ColumnSize(ColumnWidth width) => Width = width;

    /// <summary>As wide as the content, plus a part of the width that is left over.</summary>
    public static ColumnSize Content { get; } = new(new ColumnWidth.Content());

    /// <summary>As wide as the content, if there is enough room for all columns. Columns of other kinds get the width that is left over.</summary>
    public static ColumnSize Fit { get; } = new(new ColumnWidth.Content(Grows: false));

    internal ColumnWidth Width { get; }

    /// <summary>Always the same width.</summary>
    /// <param name="width">The width.</param>
    public static ColumnSize Fixed(Length width) => new(new ColumnWidth.Fixed(width.NotNegative(nameof(width))));

    /// <summary>A share of the width that other columns leave.</summary>
    /// <param name="weight">A column with 2 is twice as wide as one with 1.</param>
    public static ColumnSize Share(double weight) => weight > 0 && double.IsFinite(weight)
        ? new(new ColumnWidth.Share(weight))
        : throw new ArgumentOutOfRangeException(nameof(weight), weight, "A share must be a finite number above 0.");
}
