namespace Folikon.Core;

/// <summary>Finds what somebody may have meant.</summary>
internal static class Suggestions
{
    private const int Most = 3, LongestCompared = 100;

    /// <summary>The names that are most similar to a wrong one, or none if all of them are quite different.</summary>
    public static IReadOnlyList<string> For(string wrong, IEnumerable<string> names) =>
        [.. names.Select(n => (Name: n, Distance: Distance(n, wrong))).Where(n => n.Distance <= Math.Max(2, wrong.Length / 2))
            .OrderBy(n => n.Distance).ThenBy(n => n.Name, StringComparer.Ordinal).Take(Most).Select(n => n.Name)];

    /// <summary>How many letters have to be changed, added or removed to turn one text into the other.</summary>
    private static int Distance(string a, string b)
    {
        (a, b) = (a[..Math.Min(a.Length, LongestCompared)].ToUpperInvariant(), b[..Math.Min(b.Length, LongestCompared)].ToUpperInvariant());
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var diagonal = row[0];
            row[0] = i;
            for (var j = 1; j <= b.Length; j++)
                (diagonal, row[j]) = (row[j], Math.Min(Math.Min(row[j], row[j - 1]) + 1, diagonal + (a[i - 1] == b[j - 1] ? 0 : 1)));
        }
        return row[^1];
    }
}
