using Folikon.Core.Formatting;
using Folikon.Core.Text;

namespace Folikon;

/// <summary>Describes a document: its settings, and its content from top to bottom. The order of settings does not matter.</summary>
public sealed class DocumentBuilder : ContainerBuilder
{
    internal DocumentBuilder() : base(new DocumentSettings(), place: null) { }

    /// <summary>Sets the title, which viewers show in the window and screen readers read first. Every document needs one.</summary>
    /// <param name="title">The title, such as "Invoice 2026-117".</param>
    public DocumentBuilder Title(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        return Set(s => s.Title = title);
    }

    /// <summary>Sets who wrote the document.</summary>
    /// <param name="author">A person or company.</param>
    public DocumentBuilder Author(string? author) => Set(s => s.Author = author);

    /// <summary>Sets what the document is about.</summary>
    /// <param name="subject">A short description.</param>
    public DocumentBuilder Subject(string? subject) => Set(s => s.Subject = subject);

    /// <summary>Sets words for searching.</summary>
    /// <param name="keywords">The words.</param>
    public DocumentBuilder Keywords(params string[] keywords)
    {
        ArgumentNullException.ThrowIfNull(keywords);
        return Set(s => s.Keywords = [.. keywords]);
    }

    /// <summary>
    /// Sets the language of the text and how numbers, money and dates are written. Every document needs one.
    /// The settings of the computer are never used.
    /// </summary>
    /// <param name="name">A language and country, such as "de-DE" or "fr-BE".</param>
    /// <exception cref="DocumentException">The culture is not known. The message lists all of them.</exception>
    public DocumentBuilder Culture(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var culture = CultureFormat.Get(name);
        return Set(s => s.Culture = culture);
    }

    /// <summary>Sets when the document was made. Without it, that is now. With a fixed date, the same content always gives the same file.</summary>
    /// <param name="date">The date and time.</param>
    public DocumentBuilder Created(DateTimeOffset date) => Set(s => s.Created = date);

    /// <summary>Sets fonts, colours and sizes.</summary>
    /// <param name="theme">The theme.</param>
    public DocumentBuilder Theme(Theme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        return Set(s => s.Theme = theme);
    }

    /// <summary>Sets the size of the pages. Without it, they are A4.</summary>
    /// <param name="size">The size, such as <see cref="PageSize.A4"/> or <c>PageSize.A4.Landscape()</c>.</param>
    public DocumentBuilder Page(PageSize size)
    {
        ArgumentNullException.ThrowIfNull(size);
        return Set(s => s.PageSize = size);
    }

    /// <summary>Sets the same margin on all sides. Without it, it is 20 mm.</summary>
    /// <param name="all">The margin.</param>
    public DocumentBuilder Margins(Length all) => Margins(all, all, all, all);

    /// <summary>Sets the margins of all pages.</summary>
    /// <param name="top">Above the header or content.</param>
    /// <param name="right">On the right.</param>
    /// <param name="bottom">Below the footer or content.</param>
    /// <param name="left">On the left.</param>
    public DocumentBuilder Margins(Length top, Length right, Length bottom, Length left) =>
        Set(s => s.Margins = new(top.NotNegative(nameof(top)), right.NotNegative(nameof(right)), bottom.NotNegative(nameof(bottom)), left.NotNegative(nameof(left))));

    /// <summary>
    /// Sets what is at the top of every page. Screen readers skip it, so information that is only there,
    /// such as the address of the sender, should also be in the document.
    /// </summary>
    /// <param name="content">Adds the content.</param>
    public DocumentBuilder Header(Action<ContainerBuilder> content) => Set(s => s.Header = Nested("the header", content));

    /// <summary>Sets another header for the first page. Without content, the first page has none.</summary>
    /// <param name="content">Adds the content.</param>
    public DocumentBuilder FirstPageHeader(Action<ContainerBuilder> content) => Set(s => s.FirstHeader = Nested("the header", content));

    /// <summary>Sets what is at the bottom of every page. Screen readers skip it.</summary>
    /// <param name="content">Adds the content.</param>
    public DocumentBuilder Footer(Action<ContainerBuilder> content) => Set(s => s.Footer = Nested("the footer", content));

    /// <summary>
    /// Sets a picture behind everything on all pages, such as a letterhead. It is as large as possible within the page and
    /// in its middle. Screen readers skip it, so what matters in it should also be in the document.
    /// </summary>
    /// <param name="image">The picture, or null for none.</param>
    public DocumentBuilder Background(ImageSource? image) => Set(s => s.Background = image);

    /// <summary>Sets another background for the first page.</summary>
    /// <param name="image">The picture, or null for none on this page.</param>
    public DocumentBuilder FirstPageBackground(ImageSource? image) => Set(s => s.FirstBackground = (true, image));

    /// <summary>
    /// Adds a part with other pages, for example a wide table on landscape pages. It begins on a new page, and so does what
    /// follows it.
    /// </summary>
    /// <param name="content">Sets the pages and adds the content.</param>
    /// <example><code>doc.Section(s => { s.Page(PageSize.A4.Landscape()); s.Heading("Appendix"); });</code></example>
    public SectionBuilder Section(Action<SectionBuilder> content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var section = new SectionBuilder(Settings);
        content(section);
        Add(new SectionPlace(section));
        return section;
    }

    /// <summary>
    /// Shows a replacement sign for characters that no font contains, and adds a warning. Without this, saving
    /// stops with a <see cref="MissingCharacterException"/>, so that no faulty document goes out unnoticed.
    /// </summary>
    public DocumentBuilder ReplaceMissingCharacters() => Set(s => s.MissingCharacters = MissingCharacterPolicy.Substitute);

    /// <summary>Puts a file into the document, such as the data of an invoice or the terms of delivery.</summary>
    /// <param name="attachment">The file.</param>
    public DocumentBuilder Attach(Attachment attachment)
    {
        ArgumentNullException.ThrowIfNull(attachment);
        return Set(s => s.Attachments.Add(attachment));
    }

    /// <summary>True if a file with this name is attached. Like on many computers, capital letters make no difference.</summary>
    /// <param name="name">The name, such as "factur-x.xml".</param>
    public bool HasAttachment(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Settings.Attachments.Exists(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Adds metadata that another standard asks for. Title, author and the like have their own methods.</summary>
    /// <param name="schema">The metadata.</param>
    public DocumentBuilder Metadata(MetadataSchema schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        return Set(s => s.Metadata.Add(schema));
    }

    /// <summary>Adds a warning to <see cref="PdfDocument.Warnings"/>. This is for libraries that build on Folikon and find something that is not quite right.</summary>
    /// <param name="code">A code that programs can check for. Codes that begin with FOL belong to Folikon.</param>
    /// <param name="message">What is not right, where, and how to fix it.</param>
    public DocumentBuilder Warn(string code, string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        return Set(s => s.Warnings.Add(new(code, message)));
    }

    /// <summary>Leaves out the bookmarks, which readers show next to the pages. Without this, all headings are bookmarks if there are at least two.</summary>
    public DocumentBuilder NoBookmarks() => Set(s => s.HasBookmarks = false);

    /// <summary>Draws a thin line around each block, to see why something is where it is. Only for development.</summary>
    public DocumentBuilder ShowOutlines() => Set(s => s.ShowsOutlines = true);

    private DocumentBuilder Set(Action<DocumentSettings> change)
    {
        change(Settings);
        return this;
    }
}
