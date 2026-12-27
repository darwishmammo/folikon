namespace Folikon.EInvoice;

/// <summary>What you can change in the ready-made design. For everything else, make your own layout and add the data with AttachInvoice.</summary>
public sealed record InvoiceDesign
{
    /// <summary>The logo. It is made to fit into 50 by 18 mm. Without one, the seller's name is there.</summary>
    public ImageSource? Logo { get; init; }

    /// <summary>The colour of the title and of what matters most. Text on it is made white or dark, so that it can always be read.</summary>
    public Color Accent { get; init; } = Color.FromHex("#1F4E79");

    /// <summary>The font. It needs a bold style.</summary>
    public FontFamily Font { get; init => field = Given.NotNull(value); } = FontFamily.BuiltIn;

    /// <summary>Fonts for characters that <see cref="Font"/> does not contain, such as arrows. The built-in font is always the last one.</summary>
    public IReadOnlyList<FontFamily> Fallbacks { get; init => field = Given.List(value); } = [];

    /// <summary>
    /// Shows a replacement sign for characters that no font contains, and adds a warning to the document. Without this, saving
    /// stops with a <see cref="MissingCharacterException"/>, so that no faulty invoice goes out unnoticed.
    /// </summary>
    public bool ReplacesMissingCharacters { get; init; }

    /// <summary>The seller's website, which appears at the bottom of the pages.</summary>
    public string? Website { get; init => field = Given.Optional(value); }

    /// <summary>When the file was made. Without it, that is now. With a fixed date, the same invoice always gives the same file.</summary>
    public DateTimeOffset? Created { get; init; }

    /// <summary>What the data are for the page. The usual value is right everywhere, and the only one that is allowed in Germany.</summary>
    public AttachmentRelationship Relationship { get; init; } = AttachmentRelationship.Alternative;
}
