using System.Globalization;
using Folikon.Core.Documents;
using Folikon.Layout;
using Folikon.Layout.Blocks;
using Folikon.Layout.Pages;
using Folikon.Layout.Text;

namespace Folikon;

/// <summary>A document that can be saved, several times and by several threads if needed.</summary>
/// <remarks>
/// Pages are written as soon as they are finished, so long documents need little memory. If an error occurs
/// halfway, a stream has already received the first pages. Files are only replaced when everything went well.
/// </remarks>
public sealed class PdfDocument
{
    private readonly DocumentBuilder _content;
    private volatile IReadOnlyList<Diagnostic> _warnings = [];

    internal PdfDocument(DocumentBuilder content) => _content = content;

    /// <summary>What was not quite right when the document was last saved, such as characters that had to be replaced.</summary>
    public IReadOnlyList<Diagnostic> Warnings => _warnings;

    /// <summary>Saves the document as a file. An existing file is replaced, but only if there is no error.</summary>
    /// <param name="path">The file.</param>
    /// <exception cref="FolikonException">The document cannot be created. The message says why and what to do.</exception>
    public void Save(string path)
    {
        var temporary = TemporaryPath(path);
        try
        {
            using (var file = File.Create(temporary)) Save(file);
            File.Move(temporary, path, overwrite: true);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }

    /// <summary>Writes the document to a stream, which stays open. The stream only has to accept data.</summary>
    /// <param name="stream">Where to write.</param>
    /// <exception cref="FolikonException">The document cannot be created. The message says why and what to do.</exception>
    public void Save(Stream stream)
    {
        var (layout, writer, warnings) = Prepare(stream);
        layout.Write(writer);
        _warnings = warnings;
    }

    /// <summary>
    /// Saves the document as a file. An existing file is replaced, but only if there is no error. Only writing is asynchronous.
    /// The pages are created on the thread that calls this method, so a program with windows should use <c>Task.Run</c>.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="cancellationToken">Stops the work, also before the first page.</param>
    /// <exception cref="FolikonException">The document cannot be created. The message says why and what to do.</exception>
    public async Task SaveAsync(string path, CancellationToken cancellationToken = default)
    {
        var temporary = TemporaryPath(path);
        try
        {
            var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 1, FileOptions.Asynchronous);
            await using (file.ConfigureAwait(false)) await SaveAsync(file, cancellationToken).ConfigureAwait(false);
            File.Move(temporary, path, overwrite: true);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }

    /// <summary>
    /// Writes the document to a stream, which stays open. Only writing is asynchronous. The pages are created on the thread
    /// that calls this method, so a program with windows should use <c>Task.Run</c>.
    /// </summary>
    /// <param name="stream">Where to write.</param>
    /// <param name="cancellationToken">Stops the work, also before the first page.</param>
    /// <exception cref="FolikonException">The document cannot be created. The message says why and what to do.</exception>
    public async Task SaveAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        var (layout, writer, warnings) = Prepare(stream);
        await layout.WriteAsync(writer, cancellationToken).ConfigureAwait(false);
        _warnings = warnings;
    }

    /// <summary>Creates the document in memory.</summary>
    /// <returns>The content of the PDF file.</returns>
    /// <exception cref="FolikonException">The document cannot be created. The message says why and what to do.</exception>
    public byte[] ToArray()
    {
        var stream = new MemoryStream();
        Save(stream);
        return stream.ToArray();
    }

    /// <summary>In the same folder, because only then can a finished file replace the old one in a single step.</summary>
    private static string TemporaryPath(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var full = Path.GetFullPath(path);
        var folder = Path.GetDirectoryName(full) ?? throw new ArgumentException($"'{path}' is not a file name. Add one, such as \"invoice.pdf\".", nameof(path));
        if (!Directory.Exists(folder)) throw new DirectoryNotFoundException($"The folder '{folder}' does not exist. Create it before saving the document, for example with Directory.CreateDirectory.");
        return Path.Combine(folder, $".{Path.GetFileName(full)}.{Guid.NewGuid():N}.tmp");
    }

    private static void CheckPage(PageSize page, Edges margins)
    {
        foreach (var side in new[] { page.Width.Points, page.Height.Points })
            if (!(side >= DocumentWriter.MinPageSize && side <= DocumentWriter.MaxPageSize))
                throw new DocumentException(string.Create(CultureInfo.InvariantCulture, $"A page cannot be {side:0.##} points wide or high. Each side must have at least {DocumentWriter.MinPageSize} points (1 millimetre) and at most {DocumentWriter.MaxPageSize} points (5 metres)."));
        Check("left and right", margins.Left + margins.Right, page.Width.Points, "wide");
        Check("top and bottom", margins.Top + margins.Bottom, page.Height.Points, "high");

        static void Check(string sides, double margins, double size, string direction)
        {
            const double pointsPerMm = 72 / 25.4;
            if (margins >= size)
                throw new DocumentException(string.Create(CultureInfo.InvariantCulture,
                    $"The {sides} margins are {margins / pointsPerMm:0.#} mm together, but the page is only {size / pointsPerMm:0.#} mm {direction}. Use smaller margins or a larger page."));
        }
    }

    /// <summary>The sections, and what is before, between and after them.</summary>
    private static IEnumerable<(IReadOnlyList<IBlockSource> Content, SectionBuilder? Section)> Parts(IReadOnlyList<IBlockSource> content)
    {
        var between = new List<IBlockSource>();
        foreach (var source in content)
        {
            if (source is not SectionPlace { Section: var section })
            {
                between.Add(source);
                continue;
            }
            if (between.Count > 0) yield return (between, null);
            between = [];
            yield return (section.Content, section);
        }
        if (between.Count > 0) yield return (between, null);
    }

    private (DocumentLayout Layout, DocumentWriter Writer, List<Diagnostic> Warnings) Prepare(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        const double marginTextSize = 0.8, gap = 14;
        var settings = _content.Settings;
        var writer = new DocumentWriter(stream, new()
        {
            Title = settings.Title,
            Language = settings.Culture?.Name,
            Created = settings.Created!.Value,
            Author = settings.Author,
            Subject = settings.Subject,
            Keywords = settings.Keywords,
            Files = [.. settings.Attachments.Select(a => a.File)],
            Extensions = [.. settings.Metadata.Select(m => new MetadataExtension(m.Name, m.NamespaceUri, m.Prefix, [.. m.Properties.Select(p => new MetadataValue(p.Name, p.Value, p.Description))]))],
        });
        if (_content.IsEmpty) throw new DocumentException("The document is empty. Add content, for example doc.Paragraph(\"Hello\").");

        List<Diagnostic> warnings = [];
        var known = new HashSet<Diagnostic>();
        foreach (var warning in settings.Warnings) Report(warning);
        var theme = settings.Theme;
        var style = new TextStyle(theme.Font.Fonts, theme.TextSize, theme.Text.Rgb, settings.Culture!.Name, LineHeight: theme.LineHeight);
        var margins = new BuildContext(theme, settings.Culture, style with { Size = marginTextSize * theme.TextSize, Color = theme.Muted.Rgb }, Report);
        var anchors = new AnchorList();
        var body = margins with { Style = style, Anchors = anchors };
        List<Section> sections = [.. Parts(_content.Content).Select(p => new Section(new StackBlock([.. p.Content.Select(c => c.Build(body))]), TemplateFor(p.Section)))];
        anchors.Check();
        if (anchors.HasContents) anchors.NameHeadings();
        if (settings.HasBookmarks) writer.SetOutline(anchors.Bookmarks(), isOpen: anchors.HasContents);
        var context = new LayoutContext([.. theme.Fallbacks.Select(f => f.Fonts)], settings.MissingCharacters, Report) { Headings = anchors.Headings };
        return (new DocumentLayout(sections, context), writer, warnings);

        PageTemplate TemplateFor(SectionBuilder? section)
        {
            var (page, edges) = (section?.PageSize ?? settings.PageSize, section?.PageMargins ?? settings.Margins);
            CheckPage(page, edges);
            return new(page.Width.Points, page.Height.Points, edges, (section?.PageHeader ?? settings.Header)?.Build(margins), settings.FirstHeader?.Build(margins),
                (section?.PageFooter ?? settings.Footer)?.Build(margins), gap, settings.ShowsOutlines,
                Background(section?.PageBackground is { IsSet: true } own ? own.Image : settings.Background), settings.FirstBackground.IsSet ? Background(settings.FirstBackground.Image) : null);
        }

        PageBackground Background(ImageSource? image)
        {
            foreach (var warning in image?.Warnings ?? []) Report(warning);
            return new(image?.Image, image?.Name ?? "", style);
        }

        void Report(Diagnostic warning)
        {
            if (known.Add(warning)) warnings.Add(warning);
        }
    }
}
