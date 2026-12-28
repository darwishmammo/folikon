using Folikon.Core;
using Folikon.Core.Documents;
using Folikon.Core.Objects;
using Folikon.Layout.Text;

namespace Folikon;

/// <summary>The places of a document that links can lead to, and the links that need them.</summary>
internal sealed class AnchorList
{
    private const int LongestTitle = 1000;

    private readonly Dictionary<string, Anchor?> _named = new(StringComparer.Ordinal);
    private readonly List<string> _used = [];
    private readonly List<Anchor> _headings = [];

    /// <summary>All headings that have a text, in the order of the document.</summary>
    public IReadOnlyList<Anchor> Headings => _headings;

    /// <summary>True if the document has a table of contents.</summary>
    public bool HasContents { get; private set; }

    /// <summary>Called for a table of contents. Returns which heading is the next one after it.</summary>
    public int AddContents()
    {
        HasContents = true;
        return _headings.Count;
    }

    /// <summary>Adds a paragraph or heading, in the order of the document.</summary>
    /// <param name="anchor">The place.</param>
    /// <param name="name">Its name, if it has one.</param>
    /// <param name="isEmpty">True if it has no text, so that it will be nowhere.</param>
    public void Add(Anchor anchor, string? name, bool isEmpty)
    {
        if (anchor.HeadingLevel > 0 && !isEmpty) _headings.Add(anchor);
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

    /// <summary>Gives names to headings that have none, so that bookmarks and the table of contents can lead to them.</summary>
    public void NameHeadings()
    {
        var number = 0;
        foreach (var heading in _headings.Where(h => h.Destination is null))
        {
            do heading.Destination = FormattableString.Invariant($"heading-{++number}");
            while (_named.ContainsKey(heading.Destination));
        }
    }

    /// <summary>The headings as bookmarks. Checkers ask for them as soon as there is one heading.</summary>
    public IReadOnlyList<OutlineEntry> Bookmarks()
    {
        if (_headings.Count == 0) return [];
        NameHeadings();
        return [.. _headings.Select(h => new OutlineEntry(PdfString.Shorten(h.Text, LongestTitle), h.HeadingLevel, h.Destination!))];
    }

    private string Suggest(string name)
    {
        var similar = Suggestions.For(name, _named.Keys);
        return similar.Count > 0 ? $"Similar names are {string.Join(", ", similar.Select(n => $"'{n}'"))}."
            : $"Give the name to a heading or paragraph, for example doc.Heading(\"Appendix\").Anchor(\"{name}\").";
    }
}
