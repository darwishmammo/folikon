using System.Text;
using Folikon;

namespace Folikon.Samples;

/// <summary>Draws the charts of the report as SVG, like a chart library would. The numbers are the same as in its tables.</summary>
internal static class ReportCharts
{
    private const string Ink = "#101828", Muted = "#667085", Grid = "#E4E7EC", Now = "#2F6DA8", Before = "#D9772B";

    /// <summary>One bar for each value, with the value at its end.</summary>
    public static ImageSource Bars(string name, IReadOnlyList<(string Label, decimal Value)> values, Formats formats)
    {
        const int left = 150, right = 70, step = 30, thickness = 18, width = 620;
        var most = values.Max(v => v.Value);
        var svg = Start(width, step * values.Count + 12);
        foreach (var (i, (label, value)) in values.Index())
        {
            var (y, length) = (6 + step * i + (step - thickness) / 2, (double)(value / most) * (width - left - right));
            svg.Append(FormattableString.Invariant($"<text x='{left - 10}' y='{y + 13.5}' text-anchor='end'>{label}</text>"));
            // Square where it begins and round where it ends.
            svg.Append(FormattableString.Invariant($"<path d='M{left} {y}h{length - 4:0.##}a4 4 0 0 1 4 4v{thickness - 8}a4 4 0 0 1-4 4H{left}z' fill='{Now}'/>"));
            svg.Append(FormattableString.Invariant($"<text x='{left + length + 8:0.##}' y='{y + 13.5}' font-weight='600'>{formats.Number(value, 0)}</text>"));
        }
        svg.Append(FormattableString.Invariant($"<path d='M{left} 2V{step * values.Count + 10}' stroke='{Muted}'/>"));
        return End(svg, name);
    }

    /// <summary>The months of two years as lines.</summary>
    public static ImageSource Months(string name, IReadOnlyList<decimal> before, IReadOnlyList<decimal> now, string[] months, Formats formats)
    {
        const int left = 56, top = 34, plotWidth = 500, plotHeight = 170, width = 620;
        var step = StepFor(before.Concat(now).Max());
        var highest = Math.Ceiling(before.Concat(now).Max() / step) * step;
        double X(int month) => left + (month + 0.5) * plotWidth / 12;
        double Y(decimal value) => top + plotHeight * (1 - (double)(value / highest));

        var svg = Start(width, top + plotHeight + 30);
        // The names of both lines, because they often cross.
        svg.Append(FormattableString.Invariant($"<path d='M{left} 12h18' stroke='{Now}' stroke-width='2'/><text x='{left + 24}' y='16.5'>2026</text><path d='M{left + 76} 12h18' stroke='{Before}' stroke-width='2'/><text x='{left + 100}' y='16.5'>2025</text>"));
        for (var value = 0m; value <= highest; value += step)
        {
            svg.Append(FormattableString.Invariant($"<path d='M{left} {Y(value):0.##}h{plotWidth}' stroke='{(value == 0 ? Muted : Grid)}'/>"));
            svg.Append(FormattableString.Invariant($"<text x='{left - 8}' y='{Y(value) + 4:0.##}' text-anchor='end' fill='{Muted}' font-size='11'>{formats.Number(value, 0)}</text>"));
        }
        for (var month = 0; month < 12; month++)
            svg.Append(FormattableString.Invariant($"<text x='{X(month):0.##}' y='{top + plotHeight + 18}' text-anchor='middle' fill='{Muted}' font-size='11'>{months[month][..3]}</text>"));
        foreach (var (values, color) in new[] { (before, Before), (now, Now) })
        {
            var points = string.Join(' ', values.Select((v, i) => FormattableString.Invariant($"{X(i):0.##},{Y(v):0.##}")));
            svg.Append(FormattableString.Invariant($"<polyline points='{points}' fill='none' stroke='{color}' stroke-width='2' stroke-linejoin='round' stroke-linecap='round'/>"));
            svg.Append(FormattableString.Invariant($"<circle cx='{X(11):0.##}' cy='{Y(values[11]):0.##}' r='5' fill='{color}' stroke='white' stroke-width='2'/>"));
        }
        svg.Append(FormattableString.Invariant($"<text x='{X(11) + 12:0.##}' y='{Y(now[11]) + 4:0.##}' font-weight='600'>{formats.Number(now[11], 0)}</text>"));
        return End(svg, name);
    }

    /// <summary>A round distance, so that there are three to six lines.</summary>
    private static decimal StepFor(decimal most)
    {
        var step = 1m;
        while (most / step > 60) step *= 10;
        return step * (most / step) switch { > 30 => 10, > 12 => 5, > 6 => 2, _ => 1 };
    }

    private static StringBuilder Start(int width, int height) =>
        new(FormattableString.Invariant($"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 {width} {height}' font-family='sans-serif' font-size='12' fill='{Ink}'>"));

    private static ImageSource End(StringBuilder svg, string name) => ImageSource.FromBytes(Encoding.UTF8.GetBytes(svg.Append("</svg>").ToString()), name + ".svg");
}
