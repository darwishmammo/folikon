namespace Folikon.Core.Images;

/// <summary>Something that can be shown at any size, made of pixels or of shapes.</summary>
internal interface IPicture
{
    /// <summary>The size on a screen, in pixels of which there are 96 in an inch.</summary>
    double Width { get; }

    /// <inheritdoc cref="Width"/>
    double Height { get; }
}
