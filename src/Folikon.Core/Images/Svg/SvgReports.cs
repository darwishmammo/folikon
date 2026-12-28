using System.Globalization;

namespace Folikon.Core.Images.Svg;

/// <summary>Reports what is missing in a picture, once for each kind. All pictures inside each other share it.</summary>
internal sealed class SvgReports(Action<Diagnostic> report)
{
    /// <summary>After this many of a kind, nobody reads the next one.</summary>
    private const int MostOfAKind = 20;

    private readonly HashSet<(string Code, string Subject)> _reported = [];
    private readonly Dictionary<string, int> _counts = new(StringComparer.Ordinal);

    /// <summary>Reports a warning, unless there was one for the same subject.</summary>
    public void Once(string code, string subject, Func<string> message)
    {
        var count = _counts.GetValueOrDefault(code);
        if (count > MostOfAKind || !_reported.Add((code, subject))) return;
        _counts[code] = count + 1;
        report(new(code, count < MostOfAKind ? message() : $"The SVG picture has more problems like the last {MostOfAKind.ToString(CultureInfo.InvariantCulture)}, which are not listed."));
    }

    public void Add(Diagnostic warning) => Once(warning.Code, warning.Message, () => warning.Message);
}

/// <summary>What all pictures share that are inside each other in one file.</summary>
/// <param name="Level">In how many other SVG files a picture is.</param>
internal sealed record SvgLoading(SvgBudget Budget, SvgReports Reports, int Level = 0);
