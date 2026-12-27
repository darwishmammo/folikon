using System.Globalization;

namespace Folikon.Layout.Columns;

/// <summary>How wide a column wants to be.</summary>
internal abstract record ColumnWidth
{
    private ColumnWidth() { }

    /// <summary>A width in points.</summary>
    internal sealed record Fixed(double Points) : ColumnWidth;

    /// <summary>Part of what the other columns leave. A column with weight 2 gets twice as much as one with weight 1.</summary>
    internal sealed record Share(double Weight) : ColumnWidth;

    /// <summary>As wide as its content, if there is enough room for all columns.</summary>
    /// <param name="Grows">True if it takes a part of the width that is left over. If no column does, all of them grow.</param>
    internal sealed record Content(bool Grows = true) : ColumnWidth;
}

internal static class ColumnWidths
{
    /// <summary>Divides the available width between columns. Throws a <see cref="DocumentException"/> if the content of all columns can never fit.</summary>
    /// <param name="columns">What each column wants.</param>
    /// <param name="needs">What the content of each column needs. Not used for fixed columns.</param>
    /// <param name="available">The width for all columns together, without gaps.</param>
    /// <param name="description">What the columns belong to, for error messages.</param>
    public static double[] Solve(IReadOnlyList<ColumnWidth> columns, IReadOnlyList<WidthNeeds> needs, double available, string description)
    {
        var widths = columns.Select(c => c is ColumnWidth.Fixed f ? f.Points : 0).ToArray();
        var flexible = Enumerable.Range(0, columns.Count).Where(i => columns[i] is not ColumnWidth.Fixed).ToList();
        var least = widths.Sum() + flexible.Sum(i => needs[i].Least);
        if (least > available + Space.Tolerance)
        {
            throw new DocumentException(string.Create(CultureInfo.InvariantCulture,
                $"There is no room for {description}. Its columns need at least {least:0.#} points, but there are only {Math.Max(0, available):0.#} points. Use smaller text, fewer or narrower columns, or a wider page."));
        }

        var free = available - widths.Sum();
        if (TryUseShares(columns, needs, free, widths) || flexible.Count == 0) return widths;

        // Not everybody can have what they want. All get a common minimum, and the rest goes to those who lack most.
        var comfortable = flexible.Sum(i => needs[i].Comfortable);
        var full = flexible.Sum(i => needs[i].Full);
        if (full <= free)
        {
            var anyGrows = flexible.Exists(Grows);
            Divide(free - full, i => needs[i].Full, i => anyGrows && !Grows(i) ? 0 : needs[i].Full);
        }
        else if (comfortable <= free) Divide(free - comfortable, i => needs[i].Comfortable, i => needs[i].Full - needs[i].Comfortable);
        else Divide(free - flexible.Sum(i => needs[i].Least), i => needs[i].Least, i => needs[i].Comfortable - needs[i].Least);
        return widths;

        bool Grows(int i) => columns[i] is not ColumnWidth.Content { Grows: false };

        void Divide(double rest, Func<int, double> minimum, Func<int, double> weight)
        {
            var total = flexible.Sum(weight);
            foreach (var i in flexible) widths[i] = minimum(i) + (total > 0 ? rest * weight(i) / total : rest / flexible.Count);
        }
    }

    /// <summary>Gives content columns their full width and divides the rest, unless that would break words in a share column.</summary>
    private static bool TryUseShares(IReadOnlyList<ColumnWidth> columns, IReadOnlyList<WidthNeeds> needs, double free, double[] widths)
    {
        var totalWeight = columns.Sum(c => c is ColumnWidth.Share s ? s.Weight : 0);
        if (totalWeight <= 0) return false;
        var rest = free - columns.Index().Sum(c => c.Item is ColumnWidth.Content ? needs[c.Index].Full : 0);
        foreach (var (i, column) in columns.Index())
            if (column is ColumnWidth.Share share && rest * share.Weight / totalWeight < needs[i].Comfortable - Space.Tolerance) return false;
        foreach (var (i, column) in columns.Index())
        {
            if (column is ColumnWidth.Share share) widths[i] = Math.Max(0, rest) * share.Weight / totalWeight;
            else if (column is ColumnWidth.Content) widths[i] = needs[i].Full;
        }
        return true;
    }

    /// <summary>The width that all columns need together.</summary>
    public static WidthNeeds Total(IReadOnlyList<ColumnWidth> columns, IReadOnlyList<WidthNeeds> needs)
    {
        var total = default(WidthNeeds);
        foreach (var (i, column) in columns.Index())
        {
            var need = column is ColumnWidth.Fixed f ? new(f.Points, f.Points, f.Points) : needs[i];
            total = new(total.Least + need.Least, total.Comfortable + need.Comfortable, total.Full + need.Full);
        }
        return total;
    }
}
