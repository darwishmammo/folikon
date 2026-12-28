namespace Folikon.Layout.Text;

/// <summary>A place in the document that links and bookmarks can lead to. Every heading is one.</summary>
/// <param name="name">Its name, or null for a heading that nobody has named.</param>
/// <param name="text">The text of the heading or paragraph.</param>
/// <param name="headingLevel">1 to 6, or 0 for a paragraph.</param>
internal sealed class Anchor(string? name, string text, int headingLevel)
{
    public string Text => text;
    public int HeadingLevel => headingLevel;

    /// <summary>The language of the text, if it is not that of the document.</summary>
    public string? Language { get; init; }

    /// <summary>What the place is called in the file. Without it, nothing can lead there.</summary>
    public string? Destination { get; set; } = name;
}
