using System.Security.Cryptography;
using Folikon.Core.Images;
using Folikon.Core.Images.Svg;

namespace Folikon.Core.Drawing;

/// <summary>A picture made of shapes, which is sharp at any size. Never changes after loading, so threads and documents can share it.</summary>
internal sealed class VectorPicture : IPicture
{
    internal VectorPicture(double width, double height, IReadOnlyList<DrawingStep> steps, string contentHash) => (Width, Height, Steps, ContentHash, Depth) = (width, height, steps, contentHash, DrawingStep.DepthOf(steps));

    /// <summary>The size in pixels, of which there are 96 in an inch.</summary>
    public double Width { get; }

    /// <inheritdoc cref="Width"/>
    public double Height { get; }

    public IReadOnlyList<DrawingStep> Steps { get; }

    /// <summary>How many steps are inside each other at most.</summary>
    public int Depth { get; }

    /// <summary>What readers have to draw each time that the picture is shown.</summary>
    public DrawnWork Work { get; private init; }

    /// <summary>All texts in the picture and in pictures inside it.</summary>
    public IReadOnlyList<TextSpan> Texts => field ??= [.. TextsIn(Steps)];

    /// <summary>The same for files with the same content.</summary>
    public string ContentHash { get; }

    /// <summary>True if a file looks like XML or a compressed file. Whether it really is a picture shows when it is loaded.</summary>
    public static bool IsSvg(ReadOnlySpan<byte> file)
    {
        if (file.StartsWith(SvgDocument.GzipSignature)) return true;
        if (file.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])) file = file[3..];
        // UTF-16 has an extra byte for each letter.
        else if (file.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]) || file.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF])) return file.Length > 3 && (file[2] == '<' || file[3] == '<');
        var start = file.IndexOfAnyExcept(" \t\r\n"u8);
        return start >= 0 && file[start] == '<';
    }

    private static IEnumerable<TextSpan> TextsIn(IReadOnlyList<DrawingStep> steps) => steps.SelectMany(s => s switch
    {
        DrawingStep.Text text => text.Spans,
        DrawingStep.Group group => TextsIn(group.Content),
        DrawingStep.Clip clip => TextsIn(clip.Content),
        DrawingStep.Mask mask => TextsIn(mask.Shape).Concat(TextsIn(mask.Content)),
        DrawingStep.Image { Picture: VectorPicture picture } => picture.Texts,
        _ => [],
    });

    /// <summary>Reads an SVG file.</summary>
    /// <param name="svg">The complete file, which can also be compressed.</param>
    /// <param name="report">Receives warnings about what cannot be drawn.</param>
    public static VectorPicture Load(ReadOnlyMemory<byte> svg, Action<Diagnostic> report) => Load(svg, new SvgLoading(new(), new(report)));

    /// <summary>Reads an SVG file that can be inside another one.</summary>
    internal static VectorPicture Load(ReadOnlyMemory<byte> svg, SvgLoading loading)
    {
        var before = loading.Budget.Drawn;
        var (width, height, steps) = SvgReader.Read(SvgDocument.Load(svg, loading.Budget), loading);
        return new(width, height, steps, Convert.ToHexString(SHA256.HashData(svg.Span))) { Work = loading.Budget.Drawn - before };
    }
}
