using Folikon.Core.Documents;

namespace Folikon.Core.Drawing;

/// <summary>What an area or line is filled with.</summary>
internal abstract record Paint
{
    private Paint() { }

    /// <summary>One colour. An opacity of 1 hides what is behind it.</summary>
    internal sealed record Solid(RgbColor Color, double Opacity) : Paint;
}

internal enum LineCap { Butt, Round, Square }

internal enum LineJoin { Miter, Round, Bevel }

/// <summary>How lines are drawn.</summary>
/// <param name="MiterLimit">How far a pointed corner may stick out, as a multiple of the width.</param>
/// <param name="Dashes">The lengths of lines and gaps in turn, or empty for a line without gaps.</param>
internal sealed record Pen(double Width, LineCap Cap, LineJoin Join, double MiterLimit, IReadOnlyList<double> Dashes, double DashOffset);

/// <summary>
/// Something that is drawn. All paths are in the units of the picture, with y growing downwards, and nothing refers to
/// anything else.
/// </summary>
internal abstract record DrawingStep
{
    private DrawingStep() { }

    internal sealed record Fill(VectorPath Path, Paint Paint, bool EvenOdd) : DrawingStep;

    /// <summary>A line along a path. The matrix changes the path and the shape of the pen.</summary>
    internal sealed record Stroke(VectorPath Path, Paint Paint, Pen Pen, Matrix Matrix) : DrawingStep;

    /// <summary>Shows only what is inside a path.</summary>
    internal sealed record Clip(VectorPath Path, bool EvenOdd, IReadOnlyList<DrawingStep> Content) : DrawingStep;

    /// <summary>Several steps that fade together, as if they were one.</summary>
    internal sealed record Group(IReadOnlyList<DrawingStep> Content, double Opacity) : DrawingStep;
}
