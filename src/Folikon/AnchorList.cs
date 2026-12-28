using Folikon.Layout.Text;

namespace Folikon;

/// <summary>The places of a document that links can lead to, and the links that need them.</summary>
internal sealed class AnchorList
{
    private const int MostSuggestions = 3, LongestCompared = 100;

    private readonly Dictionary<string, Anchor?> _named = new(StringComparer.Ordinal);
    private readonly List<string> _used = [];

    /// <summary>Adds a paragraph or heading, in the order of the document.</summary>
    /// <param name="anchor">The place.</param>
    /// <param name="name">Its name, if it has one.</param>
    /// <param name="isEmpty">True if it has no text, so that it will be nowhere.</param>
    public void Add(Anchor anchor, string? name, bool isEmpty)
    {
        if (name is null) return;
        if (!_named.TryAdd(name, isEmpty ? null : anchor))
            throw new DocumentException($"Two places have the name '{name}'. Links would not know where to go, so give each a name of its own.");
    }

    /// <summary>Remembers that a link leads to a place, which can also come later in the document.</summary>
    public void Use(string name) => _used.Add(name);

    /// <summary>Finds links that lead nowhere, before anything is written. Validators do not notice them.</summary>
    public void Check()
    {
        foreach (var name in _used)
        {
            if (!_named.TryGetValue(name, out var anchor))
                throw new DocumentException($"A link leads to '{name}', but no place in the document has this name. {Suggest(name)}");
            if (anchor is null) throw new DocumentException($"A link leads to '{name}', but the paragraph with this name is empty, so it is on no page. Give it a text, or leave the link out.");
        }
    }

    private string Suggest(string name)
    {
        var similar = _named.Keys.Select(n => (Name: n, Distance: Distance(n, name))).Where(n => n.Distance <= Math.Max(2, name.Length / 2))
            .OrderBy(n => n.Distance).ThenBy(n => n.Name, StringComparer.Ordinal).Take(MostSuggestions).Select(n => $"'{n.Name}'").ToList();
        return similar.Count > 0 ? $"Similar names are {string.Join(", ", similar)}."
            : $"Give the name to a heading or paragraph, for example doc.Heading(\"Appendix\").Anchor(\"{name}\").";
    }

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
