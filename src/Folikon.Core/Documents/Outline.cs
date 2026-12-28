using Folikon.Core.Files;
using Folikon.Core.Objects;

namespace Folikon.Core.Documents;

/// <summary>A bookmark, which readers show next to the pages.</summary>
/// <param name="Title">Its text.</param>
/// <param name="Level">1 for the outermost. An entry belongs to the last one before it that has a smaller level.</param>
/// <param name="Destination">The place that it leads to.</param>
internal sealed record OutlineEntry(string Title, int Level, string Destination);

/// <summary>Writes the bookmarks as a tree. Only the outermost ones are visible at first.</summary>
internal static class Outline
{
    /// <summary>Returns the root of the tree, which belongs into the catalog.</summary>
    public static PdfReference Write(PdfFileWriter file, IReadOnlyList<OutlineEntry> entries)
    {
        var root = new Node(null, file.Reserve());
        var (nodes, open) = (new List<Node>(entries.Count), new Stack<Node>([root]));
        foreach (var entry in entries)
        {
            while (open.Peek().Entry is { } last && last.Level >= entry.Level) open.Pop();
            var parent = open.Peek();
            var node = new Node(entry, file.Reserve()) { Parent = parent, Previous = parent.Last };
            if (parent.Last is { } previous) previous.Next = node;
            parent.First ??= node;
            parent.Last = node;
            parent.Count++;
            nodes.Add(node);
            open.Push(node);
        }

        foreach (var node in nodes)
        {
            var dictionary = new PdfDictionary
            {
                ["Title"] = PdfString.FromText(node.Entry!.Title),
                ["Parent"] = node.Parent!.Reference,
                ["Dest"] = PdfString.FromText(node.Entry.Destination),
            };
            if (node.Previous is { } previous) dictionary["Prev"] = previous.Reference;
            if (node.Next is { } next) dictionary["Next"] = next.Reference;
            // Negative means closed. The number says how many entries appear when it is opened.
            if (node.Count > 0) AddChildren(dictionary, node, -node.Count);
            file.Write(node.Reference, dictionary);
        }
        var outlines = new PdfDictionary { ["Type"] = new PdfName("Outlines") };
        AddChildren(outlines, root, root.Count);
        file.Write(root.Reference, outlines);
        return root.Reference;

        static void AddChildren(PdfDictionary dictionary, Node node, int count)
        {
            dictionary["First"] = node.First!.Reference;
            dictionary["Last"] = node.Last!.Reference;
            dictionary["Count"] = new PdfInteger(count);
        }
    }

    private sealed class Node(OutlineEntry? entry, PdfReference reference)
    {
        public OutlineEntry? Entry => entry;
        public PdfReference Reference => reference;
        public Node? Parent { get; init; }
        public Node? Previous { get; init; }
        public Node? Next { get; set; }
        public Node? First { get; set; }
        public Node? Last { get; set; }
        public int Count { get; set; }
    }
}
