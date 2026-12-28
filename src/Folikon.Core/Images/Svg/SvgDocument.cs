using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml;

namespace Folikon.Core.Images.Svg;

/// <summary>An element of an SVG file with its attributes.</summary>
internal sealed class SvgElement(string name, SvgElement? parent, (string Name, string Value)[] attributes)
{
    private string? _text;
    private StringBuilder? _pieces;

    /// <summary>Its name, or an empty text if it is not part of SVG.</summary>
    public string Name => name;

    public SvgElement? Parent => parent;

    public List<SvgElement> Children { get; } = [];

    /// <summary>The text directly inside it, or null. For text elements, every piece of text is a child with the name "#text".</summary>
    public string? Text => _text ??= _pieces?.ToString();

    /// <summary>Those that <see cref="SvgNames"/> knows.</summary>
    public IReadOnlyList<(string Name, string Value)> Attributes => attributes;

    public void AddText(string text)
    {
        // Nearly always there is only one piece.
        if (_text is null && _pieces is null) _text = text;
        else
        {
            (_pieces ??= new(_text)).Append(text);
            _text = null;
        }
    }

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

    private const int MaxLevels = 1000, MaxCharactersFromEntities = 1_000_000;

    private readonly Dictionary<string, SvgElement> _byId = new(StringComparer.Ordinal);

    private SvgDocument(SvgElement root) => Root = root;

    /// <summary>How compressed files begin.</summary>
    public static ReadOnlySpan<byte> GzipSignature => [0x1F, 0x8B];

    public SvgElement Root { get; }

    /// <summary>The text of all style sheets in the order of the file.</summary>
    public List<string> StyleSheets { get; } = [];

    /// <summary>The first element with this ID.</summary>
    public SvgElement? Find(string id) => _byId.GetValueOrDefault(id);

    public static SvgDocument Load(ReadOnlyMemory<byte> file, SvgBudget budget)
    {
        try
        {
            using var data = file.Span.StartsWith(GzipSignature) ? Unpack(file, budget) : Open(file);
            if (!file.Span.StartsWith(GzipSignature)) budget.AddCharacters(data.Length);
            // Files of Illustrator need entities. Others must not be able to fill the memory with them, or to read anything else.
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Parse, XmlResolver = null, MaxCharactersFromEntities = MaxCharactersFromEntities,
                IgnoreComments = true, IgnoreProcessingInstructions = true,
            };
            data.TryGetBuffer(out var bytes);
            using var reader = EncodingOf(bytes) is { } encoding ? XmlReader.Create(new StreamReader(data, encoding), settings) : XmlReader.Create(data, settings);
            return Read(reader, budget);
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

    private static MemoryStream Open(ReadOnlyMemory<byte> file)
    {
        var array = MemoryMarshal.TryGetArray(file, out var known) ? known : new(file.ToArray());
        return new(array.Array!, array.Offset, array.Count, writable: false, publiclyVisible: true);
    }

    private static MemoryStream Unpack(ReadOnlyMemory<byte> file, SvgBudget budget)
    {
        var result = new MemoryStream();
        using var gzip = new GZipStream(Open(file), CompressionMode.Decompress);
        var buffer = new byte[81920];
        for (int count; (count = gzip.Read(buffer)) > 0;)
        {
            budget.AddCharacters(count);
            result.Write(buffer, 0, count);
        }
        result.Position = 0;
        return result;
    }

    /// <summary>
    /// The encoding that the first line names, if .NET needs help with it. Null for all usual ones. Older programs for
    /// Windows write "windows-1252", and many programs keep "utf-16" from a text that they then save as UTF-8.
    /// </summary>
    private static Encoding? EncodingOf(ReadOnlySpan<byte> data)
    {
        const int longest = 500;
        var isMarked = data.StartsWith(Encoding.UTF8.Preamble);
        if (isMarked) data = data[Encoding.UTF8.Preamble.Length..];
        if (!data.StartsWith("<?xml"u8)) return null;
        var end = data[..Math.Min(data.Length, longest)].IndexOf("?>"u8);
        if (end < 0) return null;
        var line = Encoding.Latin1.GetString(data[..end]);
        var start = line.IndexOf("encoding", StringComparison.Ordinal);
        if (start < 0 || line[start..].Split('"', '\'') is not [_, var name, _, ..]) return null;
        if (isMarked) return Encoding.UTF8;
        try
        {
            // The line itself could be read, so there is one byte for each letter.
            return Encoding.GetEncoding(name).GetByteCount("a") > 1 ? Encoding.UTF8 : null;
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException)
        {
            return CodePagesEncodingProvider.Instance.GetEncoding(name) ?? throw new ImageException($"The SVG file has the encoding '{Objects.PdfString.Shorten(name, 100)}', which Folikon does not know. Save it as UTF-8.");
        }
    }

    private static SvgDocument Read(XmlReader reader, SvgBudget budget)
    {
        reader.MoveToContent();
        if (reader.LocalName != "svg") throw new ImageException($"This is an XML file whose first element is '{Objects.PdfString.Shorten(reader.Name, 100)}', not an SVG picture.");
        // Pieces of websites have no namespace. Browsers accept them there, so people expect that they work.
        var hasNamespace = reader.NamespaceURI.Length > 0;
        SvgDocument? document = null;
        SvgElement? parent = null;
        var level = 0;
        do
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    budget.AddElement();
                    var isEmpty = reader.IsEmptyElement;
                    var name = reader.NamespaceURI == (hasNamespace ? Namespace : "") ? reader.LocalName : "";
                    var element = new SvgElement(name, parent, ReadAttributes(reader, budget));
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
                    var text = reader.Value;
                    budget.AddValues(text.Length);
                    AddText(parent, text);
                    break;
                case XmlNodeType.EntityReference:
                    throw new ImageException($"The SVG file needs '{Objects.PdfString.Shorten(reader.Name, 100)}' from another file, which Folikon never opens. Save the picture again without external parts.");
            }
        }
        while (reader.Read());
        return document!;
    }

    private static (string Name, string Value)[] ReadAttributes(XmlReader reader, SvgBudget budget)
    {
        if (reader.AttributeCount == 0) return [];
        var attributes = new List<(string Name, string Value)>();
        string? link = null;
        while (reader.MoveToNextAttribute())
        {
            if (reader.NamespaceURI.Length == 0)
            {
                if (SvgNames.Find(reader.LocalName) is { } name) attributes.Add((name, reader.Value));
            }
            else if (reader.NamespaceURI == LinkNamespace && reader.LocalName == "href") link = reader.Value;
            else if (reader.NamespaceURI == XmlNamespace && reader.LocalName == "space") attributes.Add(("xml:space", reader.Value));
        }
        reader.MoveToElement();
        // SVG 2 has it without a namespace, which wins if both are there.
        if (link is not null && !attributes.Exists(a => a.Name == "href")) attributes.Add(("href", link));
        budget.AddValues(attributes.Sum(a => (long)a.Value.Length));
        return [.. attributes];
    }

    private static void AddText(SvgElement parent, string text)
    {
        switch (parent.Name)
        {
            case "style":
                parent.AddText(text);
                break;
            case "text" or "tspan" or "textPath" or "a" or "tref":
                if (parent.Children is not [.., { Name: TextNode } last]) parent.Children.Add(last = new(TextNode, parent, []));
                last.AddText(text);
                break;
        }
    }

    private static bool IsStyleSheet(SvgElement style) => style.Attribute("type")?.Trim() is null or "" || style.Attribute("type")!.Trim().Equals("text/css", StringComparison.OrdinalIgnoreCase);
}
