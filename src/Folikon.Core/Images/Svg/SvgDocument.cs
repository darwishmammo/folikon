using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Xml;

namespace Folikon.Core.Images.Svg;

/// <summary>An element of an SVG file with its attributes.</summary>
internal sealed class SvgElement(string name, SvgElement? parent, (string Name, string Value)[] attributes)
{
    /// <summary>Its name, or an empty text if it is not part of SVG.</summary>
    public string Name => name;

    public SvgElement? Parent => parent;

    public List<SvgElement> Children { get; } = [];

    /// <summary>The text directly inside it, or null. For text elements, every piece of text is a child with the name "#text".</summary>
    public string? Text { get; set; }

    public IReadOnlyList<(string Name, string Value)> Attributes => attributes;

    public string? Attribute(string attributeName)
    {
        foreach (var (name, value) in attributes)
            if (name == attributeName) return value;
        return null;
    }
}

/// <summary>Reads the XML of an SVG file. The file can come from anywhere, so everything has a limit.</summary>
internal sealed class SvgDocument
{
    public const string TextNode = "#text";

    private const string Namespace = "http://www.w3.org/2000/svg", LinkNamespace = "http://www.w3.org/1999/xlink", XmlNamespace = "http://www.w3.org/XML/1998/namespace";

    private const int MaxLevels = 1000, MaxElements = 500_000, MaxCharacters = 10_000_000, MaxCharactersFromEntities = 1_000_000;

    private readonly Dictionary<string, SvgElement> _byId = new(StringComparer.Ordinal);

    private SvgDocument(SvgElement root) => Root = root;

    /// <summary>How compressed files begin.</summary>
    public static ReadOnlySpan<byte> GzipSignature => [0x1F, 0x8B];

    public SvgElement Root { get; }

    /// <summary>The text of all style sheets in the order of the file.</summary>
    public List<string> StyleSheets { get; } = [];

    /// <summary>The first element with this ID.</summary>
    public SvgElement? Find(string id) => _byId.GetValueOrDefault(id);

    public static SvgDocument Load(ReadOnlyMemory<byte> file)
    {
        try
        {
            var data = file.Span.StartsWith(GzipSignature) ? Unpack(file) : Open(file);
            CheckSize(data.Length);
            // Files of Illustrator need entities. Others must not be able to fill the memory with them, or to read anything else.
            using var reader = XmlReader.Create(data, new()
            {
                DtdProcessing = DtdProcessing.Parse, XmlResolver = null, MaxCharactersFromEntities = MaxCharactersFromEntities, MaxCharactersInDocument = MaxCharacters,
                IgnoreComments = true, IgnoreProcessingInstructions = true, CloseInput = true,
            });
            return Read(reader);
        }
        catch (XmlException e)
        {
            throw new ImageException($"The SVG file cannot be read{(e.LineNumber > 0 ? $" in line {e.LineNumber}" : "")}: {Objects.PdfString.Shorten(e.Message, 300)}", e);
        }
        catch (InvalidDataException e)
        {
            throw new ImageException("The compressed SVG file is damaged.", e);
        }
    }

    private static MemoryStream Open(ReadOnlyMemory<byte> file) =>
        MemoryMarshal.TryGetArray(file, out var array) ? new(array.Array!, array.Offset, array.Count, writable: false) : new(file.ToArray(), writable: false);

    private static MemoryStream Unpack(ReadOnlyMemory<byte> file)
    {
        var result = new MemoryStream();
        using var gzip = new GZipStream(Open(file), CompressionMode.Decompress);
        var buffer = new byte[81920];
        for (int count; (count = gzip.Read(buffer)) > 0;)
        {
            result.Write(buffer, 0, count);
            CheckSize(result.Length);
        }
        result.Position = 0;
        return result;
    }

    private static void CheckSize(long characters)
    {
        if (characters > MaxCharacters) throw new ImageException($"The SVG file has more than {MaxCharacters / 1_000_000} million characters. Use a picture with fewer details, or a PNG.");
    }

    private static SvgDocument Read(XmlReader reader)
    {
        reader.MoveToContent();
        if (reader.LocalName != "svg") throw new ImageException($"This is an XML file whose first element is '{Objects.PdfString.Shorten(reader.Name, 100)}', not an SVG picture.");
        // Pieces of websites have no namespace. Browsers accept them there, so people expect that they work.
        var hasNamespace = reader.NamespaceURI.Length > 0;
        SvgDocument? document = null;
        SvgElement? parent = null;
        var (level, count) = (0, 0);
        do
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    if (++count > MaxElements) throw new ImageException("The SVG file has more than 500,000 elements. Use a picture with fewer details, or a PNG.");
                    var isEmpty = reader.IsEmptyElement;
                    var name = reader.NamespaceURI == (hasNamespace ? Namespace : "") ? reader.LocalName : "";
                    var element = new SvgElement(name, parent, ReadAttributes(reader));
                    document ??= new(element);
                    parent?.Children.Add(element);
                    if (element.Attribute("id") is { Length: > 0 } id) document._byId.TryAdd(id, element);
                    if (isEmpty) break;
                    if (++level > MaxLevels) throw new ImageException($"The SVG file has elements that are inside more than {MaxLevels} others.");
                    parent = element;
                    break;
                case XmlNodeType.EndElement:
                    level--;
                    if (parent is { Name: "style", Text: { } sheet } style && IsStyleSheet(style)) document!.StyleSheets.Add(sheet);
                    parent = parent?.Parent;
                    break;
                case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace when parent is not null:
                    AddText(parent, reader.Value);
                    break;
                case XmlNodeType.EntityReference:
                    throw new ImageException($"The SVG file needs '{Objects.PdfString.Shorten(reader.Name, 100)}' from another file, which Folikon never opens. Save the picture again without external parts.");
            }
        }
        while (reader.Read());
        return document!;
    }

    private static (string Name, string Value)[] ReadAttributes(XmlReader reader)
    {
        if (reader.AttributeCount == 0) return [];
        var attributes = new List<(string, string)>(reader.AttributeCount);
        string? link = null;
        while (reader.MoveToNextAttribute())
        {
            if (reader.NamespaceURI.Length == 0) attributes.Add((reader.LocalName, reader.Value));
            else if (reader.NamespaceURI == LinkNamespace && reader.LocalName == "href") link = reader.Value;
            else if (reader.NamespaceURI == XmlNamespace && reader.LocalName == "space") attributes.Add(("xml:space", reader.Value));
        }
        reader.MoveToElement();
        // SVG 2 has it without a namespace, which wins if both are there.
        if (link is not null && !attributes.Exists(a => a.Item1 == "href")) attributes.Add(("href", link));
        return [.. attributes];
    }

    private static void AddText(SvgElement parent, string text)
    {
        switch (parent.Name)
        {
            case "style":
                parent.Text += text;
                break;
            case "text" or "tspan" or "textPath" or "a" or "tref":
                if (parent.Children is [.., { Name: TextNode } last]) last.Text += text;
                else parent.Children.Add(new(TextNode, parent, []) { Text = text });
                break;
        }
    }

    private static bool IsStyleSheet(SvgElement style) => style.Attribute("type")?.Trim() is null or "" || style.Attribute("type")!.Trim().Equals("text/css", StringComparison.OrdinalIgnoreCase);
}
