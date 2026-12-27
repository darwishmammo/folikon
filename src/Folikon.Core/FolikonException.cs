namespace Folikon;

/// <summary>Base class for every error Folikon reports about a document, its text, its fonts or its images.</summary>
public class FolikonException : Exception
{
    /// <summary>Creates an error.</summary>
    /// <param name="message">What is wrong, where, and how to fix it.</param>
    public FolikonException(string message) : base(message) { }

    /// <summary>Creates an error with a cause.</summary>
    /// <param name="message">What is wrong, where, and how to fix it.</param>
    /// <param name="inner">The cause.</param>
    public FolikonException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>A font cannot be read, or its licence settings forbid embedding it.</summary>
public sealed class FontException : FolikonException
{
    /// <inheritdoc/>
    public FontException(string message) : base(message) { }

    /// <inheritdoc/>
    public FontException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>An image cannot be read, or PDF cannot hold it.</summary>
public sealed class ImageException : FolikonException
{
    /// <inheritdoc/>
    public ImageException(string message) : base(message) { }

    /// <inheritdoc/>
    public ImageException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>Text contains a character that no available font, or this version of Folikon, can show.</summary>
public sealed class MissingCharacterException : FolikonException
{
    /// <inheritdoc/>
    public MissingCharacterException(string message) : base(message) { }
}

/// <summary>Something in the document has to change, such as a missing title, a text with control characters, or a table wider than the page.</summary>
public sealed class DocumentException : FolikonException
{
    /// <inheritdoc/>
    public DocumentException(string message) : base(message) { }
}
