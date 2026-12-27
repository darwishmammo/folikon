namespace Folikon;

/// <summary>Base class for every error Folikon reports about a document, its text or its fonts.</summary>
public class FolikonException : Exception
{
    public FolikonException(string message) : base(message) { }
    public FolikonException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>A font cannot be read, or its licence settings forbid embedding it.</summary>
public sealed class FontException : FolikonException
{
    public FontException(string message) : base(message) { }
    public FontException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>An image cannot be read, or PDF cannot hold it.</summary>
public sealed class ImageException : FolikonException
{
    public ImageException(string message) : base(message) { }
    public ImageException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>Text contains a character that no available font, or this version of Folikon, can show.</summary>
public sealed class MissingCharacterException : FolikonException
{
    public MissingCharacterException(string message) : base(message) { }
}

/// <summary>Something in the document has to change, such as a missing title, a text with control characters, or a table wider than the page.</summary>
public sealed class DocumentException : FolikonException
{
    public DocumentException(string message) : base(message) { }
}
