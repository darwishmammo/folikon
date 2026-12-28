using Folikon.Core.Documents;
using Folikon.Core.Drawing;

namespace Folikon.Core.Images.Svg;

internal enum SvgPaintKind { None, Color, CurrentColor, Reference }

/// <summary>What to fill something with, as the file says it.</summary>
/// <param name="Id">The gradient or pattern, for a reference.</param>
/// <param name="Fallback">What to use if the reference leads nowhere.</param>
internal sealed record SvgPaint(SvgPaintKind Kind, RgbColor Color = default, double Opacity = 1, string? Id = null, SvgPaint? Fallback = null)
{
    public static SvgPaint None { get; } = new(SvgPaintKind.None);
    public static SvgPaint Black { get; } = new(SvgPaintKind.Color);

    /// <summary>Reads a value such as "red", "none" or "url(#gradient) black". Returns null if it is not one.</summary>
    public static SvgPaint? Read(string text)
    {
        text = text.Trim();
        // Only one colour can stand in for a gradient.
        return ReadReference(text, out var rest) is { } id ? new(SvgPaintKind.Reference, Id: id, Fallback: ReadColor(rest)) : ReadColor(text);
    }

    private static SvgPaint? ReadColor(string text)
    {
        if (text.Equals("none", StringComparison.OrdinalIgnoreCase)) return None;
        if (text.Equals("currentColor", StringComparison.OrdinalIgnoreCase)) return new(SvgPaintKind.CurrentColor);
        // Colours for printers can follow, which only few programs know.
        var printer = text.IndexOf(" icc-color(", StringComparison.OrdinalIgnoreCase);
        return SvgValues.Color(printer < 0 ? text : text.AsSpan(0, printer)) is var (color, opacity) ? new(SvgPaintKind.Color, color, opacity) : null;
    }

    /// <summary>Reads "url(#id)" with or without quotes. Returns null if it is something else. The ID is empty if it leads to another file.</summary>
    public static string? ReadReference(string text, out string rest)
    {
        rest = "";
        if (!text.StartsWith("url(", StringComparison.OrdinalIgnoreCase)) return null;
        var end = text.IndexOf(')', StringComparison.Ordinal);
        if (end < 0) return null;
        rest = text[(end + 1)..].Trim();
        var address = text[4..end].Trim().Trim('"', '\'').Trim();
        return address.StartsWith('#') ? address[1..] : "";
    }
}

/// <summary>Everything that elements get from the elements around them.</summary>
internal sealed record SvgState
{
    /// <summary>From the units of the element to those of the picture.</summary>
    public Matrix Matrix { get; init; } = Matrix.Identity;

    /// <summary>What percentages refer to: the size of the innermost area with its own units.</summary>
    public (double Width, double Height) View { get; init; }

    public RgbColor Color { get; init; }
    public double ColorOpacity { get; init; } = 1;
    public SvgPaint Fill { get; init; } = SvgPaint.Black;
    public SvgPaint Stroke { get; init; } = SvgPaint.None;
    public double FillOpacity { get; init; } = 1;
    public double StrokeOpacity { get; init; } = 1;
    public bool IsEvenOdd { get; init; }

    /// <summary>The same for shapes in a clipping path.</summary>
    public bool IsClipEvenOdd { get; init; }
    public Pen Pen { get; init; } = new(1, LineCap.Butt, LineJoin.Miter, 4, [], 0);

    /// <summary>True if the line is as wide on the page as the file says, however much the shape is enlarged.</summary>
    public bool KeepsStrokeWidth { get; init; }

    /// <summary>True if the line is behind the area and not in front of it.</summary>
    public bool StrokesFirst { get; init; }

    public bool IsVisible { get; init; } = true;
    public double FontSize { get; init; } = 16;

    /// <summary>The first font that is asked for, without quotes.</summary>
    public string? FontName { get; init; }

    /// <summary>400 is usual, and 700 is bold.</summary>
    public double FontWeight { get; init; } = 400;

    public bool IsItalic { get; init; }
    public double LetterSpacing { get; init; }
    public double WordSpacing { get; init; }
    public TextAnchor Anchor { get; init; }
    public TextBaseline Baseline { get; init; }

    /// <summary>How far letters are above their line, together with all elements around them.</summary>
    public double BaselineShift { get; init; }

    /// <summary>True if several spaces stay several spaces.</summary>
    public bool KeepsSpaces { get; init; }

    public bool IsVertical { get; init; }

    /// <summary>What percentages refer to that belong to no direction, such as the width of a line.</summary>
    public double ViewDiagonal => Math.Sqrt((View.Width * View.Width + View.Height * View.Height) / 2);
}
