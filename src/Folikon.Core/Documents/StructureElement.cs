namespace Folikon.Core.Documents;

/// <summary>What a piece of content is. Screen readers use this to read and navigate a document.</summary>
internal enum StructureType { Document, Heading1, Heading2, Heading3, Heading4, Heading5, Heading6, Paragraph }

/// <summary>Part of a document's logical structure. Its content is read in the order it was added.</summary>
internal sealed class StructureElement
{
    private readonly List<Item> _items = [];

    internal StructureElement(StructureType type) => Type = type;

    /// <summary>Either an element inside this one, or marked content on a page.</summary>
    internal readonly record struct Item(StructureElement? Child, int Page, int ContentId);

    public StructureType Type { get; }

    internal IReadOnlyList<Item> Items => _items;

    internal bool IsEmpty => _items.All(i => i.Child is { IsEmpty: true });

    public StructureElement AddChild(StructureType type)
    {
        var child = new StructureElement(type);
        _items.Add(new(child, 0, 0));
        return child;
    }

    internal void AddContent(int page, int contentId) => _items.Add(new(null, page, contentId));

    internal string Tag => Type switch
    {
        StructureType.Document => "Document",
        StructureType.Paragraph => "P",
        _ => $"H{Type - StructureType.Heading1 + 1}",
    };
}
