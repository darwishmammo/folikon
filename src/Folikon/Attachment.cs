using Folikon.Core.Documents;

namespace Folikon;

/// <summary>What an attachment has to do with the document.</summary>
public enum AttachmentRelationship
{
    /// <summary>None of the others, or not known.</summary>
    Unspecified,

    /// <summary>The document was made from it, such as a text file.</summary>
    Source,

    /// <summary>The data behind something that the document shows, such as the numbers of a chart.</summary>
    Data,

    /// <summary>The same content in another form, such as an invoice as XML.</summary>
    Alternative,

    /// <summary>Something in addition to the document.</summary>
    Supplement,
}

/// <summary>A file inside the document. Readers show it in a list, from which it can be opened or saved.</summary>
public sealed class Attachment
{
    /// <summary>Describes an attachment.</summary>
    /// <param name="name">The file name, such as "data.xml".</param>
    /// <param name="content">The content of the file.</param>
    /// <param name="mediaType">Its type, such as "text/xml" or "application/pdf".</param>
    /// <param name="description">What it is, in a few words.</param>
    public Attachment(string name, byte[] content, string mediaType, string description)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(mediaType);
        ArgumentNullException.ThrowIfNull(description);
        File = new(name, content.ToArray(), mediaType, description, nameof(AttachmentRelationship.Unspecified));
    }

    /// <summary>The file name.</summary>
    public string Name => File.Name;

    /// <summary>What the attachment has to do with the document. Without it, the document says that this is not known.</summary>
    public AttachmentRelationship Relationship
    {
        get => Enum.Parse<AttachmentRelationship>(File.Relationship);
        init => File = File with { Relationship = Enum.IsDefined(value) ? value.ToString() : throw new ArgumentOutOfRangeException(nameof(value), value, "This is not one of the relationships.") };
    }

    internal EmbeddedFile File { get; private init; }

    /// <summary>Reads an attachment from a file, right away.</summary>
    /// <param name="path">The file. Its name is also the name of the attachment.</param>
    /// <param name="mediaType">Its type, such as "text/xml" or "application/pdf".</param>
    /// <param name="description">What it is, in a few words.</param>
    public static Attachment FromFile(string path, string mediaType, string description) => new(Path.GetFileName(path), System.IO.File.ReadAllBytes(path), mediaType, description);
}
