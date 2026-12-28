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
    public MissingCharacterPolicy MissingCharacters { get; set; } = MissingCharacterPolicy.Fail;
    public bool ShowsOutlines { get; set; }
    public List<Diagnostic> Warnings { get; } = [];
    public List<Attachment> Attachments { get; } = [];
    public List<MetadataSchema> Metadata { get; } = [];

    public CultureFormat NeedCulture() => Culture ?? throw new DocumentException("The document has no culture, so its language and formats are not known. Set one first, for example doc.Culture(\"de-DE\").");
}

/// <summary>What is needed to turn the content of builders into blocks.</summary>
/// <param name="Theme">How the document looks.</param>
/// <param name="Culture">How numbers and dates are written.</param>
/// <param name="Style">The style of text that sets none itself.</param>
/// <param name="Report">Receives warnings.</param>
/// <param name="BulletDepth">In how many lists with bullets the content is.</param>
/// <param name="NumberDepth">In how many lists with numbers the content is.</param>
internal sealed record BuildContext(Theme Theme, CultureFormat Culture, TextStyle Style, Action<Diagnostic> Report, int BulletDepth = 0, int NumberDepth = 0);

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
