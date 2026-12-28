using Folikon.Core.Documents;
using Folikon.Core.Formatting;
using Folikon.Core.Text;
using Folikon.Layout;
using Folikon.Layout.Blocks;
using Folikon.Layout.Text;

namespace Folikon;

/// <summary>Everything a document consists of, as collected by the builders.</summary>
internal sealed class DocumentSettings
{
    public string? Title { get; set; }
    public string? Author { get; set; }
    public string? Subject { get; set; }
    public IReadOnlyList<string> Keywords { get; set; } = [];
    public DateTimeOffset? Created { get; set; }
    public CultureFormat? Culture { get; set; }
    public Theme Theme { get; set; } = new();
    public PageSize PageSize { get; set; } = PageSize.A4;
    public Edges Margins { get; set; } = new(20.Mm.Points);
    public ContainerBuilder? Header { get; set; }
    public ContainerBuilder? FirstHeader { get; set; }
    public ContainerBuilder? Footer { get; set; }
    public ImageSource? Background { get; set; }

    /// <summary>The background of the first page, which can also be none. Without a value, it is that of the other pages.</summary>
    public (bool IsSet, ImageSource? Image) FirstBackground { get; set; }
    public MissingCharacterPolicy MissingCharacters { get; set; } = MissingCharacterPolicy.Fail;
    public bool ShowsOutlines { get; set; }
    public bool HasBookmarks { get; set; } = true;
    public List<Diagnostic> Warnings { get; } = [];
    public List<Attachment> Attachments { get; } = [];
    public List<MetadataSchema> Metadata { get; } = [];

    /// <summary>In how many other things the content is that is being added.</summary>
    private int _depth;

    /// <summary>Adds the content of something, such as a box or a cell. All of it goes through here, because the layout needs a part of the stack for each level.</summary>
    public void Fill(ContainerBuilder builder, Action<ContainerBuilder> content)
    {
        const int deepest = 100;
        if (_depth == deepest)
            throw new DocumentException($"Boxes, columns, lists or tables are inside each other on more than {deepest} levels. Show the deeper ones below each other instead. If this is a mistake, look for a method that calls itself without an end.");
        _depth++;
        try { content(builder); }
        finally { _depth--; }
    }

    public CultureFormat NeedCulture() => Culture ?? throw new DocumentException("The document has no culture, so its language and formats are not known. Set one first, for example doc.Culture(\"de-DE\").");
}

/// <summary>What is needed to turn the content of builders into blocks.</summary>
/// <param name="Theme">How the document looks.</param>
/// <param name="Culture">How numbers and dates are written.</param>
/// <param name="Style">The style of text that sets none itself.</param>
/// <param name="Report">Receives warnings.</param>
/// <param name="BulletDepth">In how many lists with bullets the content is.</param>
/// <param name="NumberDepth">In how many lists with numbers the content is.</param>
/// <param name="Anchors">Collects the places that links can lead to. In headers and footers it is null, because links do not work there.</param>
internal sealed record BuildContext(Theme Theme, CultureFormat Culture, TextStyle Style, Action<Diagnostic> Report, int BulletDepth = 0, int NumberDepth = 0, AnchorList? Anchors = null)
{
    /// <summary>Prepares a link, or gives a warning if there cannot be one here.</summary>
    public InlineLink? Use(InlineLink? link)
    {
        if (link is null) return null;
        if (Anchors is null)
        {
            Report(new("FOL012", "Links in headers and footers are plain text, because screen readers skip these places. If the link matters, put it into the document as well."));
            return null;
        }
        if (link.Target is LinkTarget.Place place) Anchors.Use(place.Name);
        return link;
    }
}

/// <summary>Something that becomes a block when the document is saved. Until then, its settings can change.</summary>
internal interface IBlockSource
{
    Block Build(BuildContext context);
}

/// <summary>Changes to a text style. What is null stays as it is.</summary>
internal sealed class TextChanges
{
    public bool Bold { get; set; }
    public bool Italic { get; set; }
    public double? Size { get; set => field = value is > 0 and <= 1000 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "A text size must be above 0 and at most 1000 points."); }
    public Color? Color { get; set; }
    public string? Language { get; private set; }
    public InlineLink? Link { get; private set; }

    public void SetLink(string address, string? description)
    {
        ArgumentNullException.ThrowIfNull(address);
        Link = new(new LinkTarget.Web(WebAddress.Check(address)), string.IsNullOrWhiteSpace(description) ? null : description);
    }

    public void SetLinkTo(string anchor) => Link = new(new LinkTarget.Place(CheckAnchor(anchor, nameof(anchor))), null);

    /// <summary>Checks the name of a place.</summary>
    public static string CheckAnchor(string name, string argument)
    {
        ArgumentNullException.ThrowIfNull(name, argument);
        return string.IsNullOrWhiteSpace(name) ? throw new DocumentException("The name of a place is empty. Use a short name, such as \"appendix\".") : name;
    }

    public void SetLanguage(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        Language = Core.Documents.DocumentProperties.IsLanguageCode(code) ? code : throw Core.Documents.DocumentProperties.WrongLanguage(code);
    }

    public TextStyle Apply(TextStyle style) => style with
    {
        Bold = style.Bold || Bold,
        Italic = style.Italic || Italic,
        Size = Size ?? style.Size,
        Color = Color?.Rgb ?? style.Color,
        Language = Language ?? style.Language,
    };
}
