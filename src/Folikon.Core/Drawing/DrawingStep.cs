using Folikon.Core.Documents;
using Folikon.Core.Images;

namespace Folikon.Core.Drawing;

/// <summary>One of the colours of a gradient.</summary>
/// <param name="Offset">Where it is, from 0 to 1.</param>
internal readonly record struct GradientStop(double Offset, RgbColor Color, double Opacity);

/// <summary>What an area or line is filled with.</summary>
internal abstract record Paint
{
    private Paint() { }

    /// <summary>The same paint, but more transparent.</summary>
    public abstract Paint Fade(double opacity);

    /// <summary>One colour. An opacity of 1 hides what is behind it.</summary>
    internal sealed record Solid(RgbColor Color, double Opacity) : Paint
    {
        public override Paint Fade(double opacity) => this with { Opacity = Opacity * opacity };
    }

    /// <summary>Colours that change from one point or circle to another. Before the first and after the last stop, the colour stays the same.</summary>
    /// <param name="Stops">At least two, in the order of their offsets. All shapes with the same gradient share this list.</param>
    /// <param name="Matrix">From the units of the gradient to those of the picture.</param>
    internal abstract record Gradient(IReadOnlyList<GradientStop> Stops, Matrix Matrix) : Paint
    {
        /// <summary>How opaque everything is, together with the opacity of each stop.</summary>
        public double Opacity { get; init; } = 1;

        /// <summary>True if the matrix only leads to a square with sides of 1, which stands for the rectangle around a text.</summary>
        public bool IsForBox { get; init; }

        /// <summary>The gradient on a text, whose size is only known when it is drawn.</summary>
        public Gradient? PlaceOn(Area? box, Matrix matrix)
        {
            if (!IsForBox) return this;
            if (box is not { Width: > 0, Height: > 0 } area) return null;
            var place = Matrix.Then(new(area.Width, 0, 0, area.Height, area.Left, area.Top)).Then(matrix);
            return place.IsUsable ? this with { Matrix = place, IsForBox = false } : null;
        }

        public override Paint Fade(double opacity) => this with { Opacity = Opacity * opacity };
    }

    internal sealed record Linear(double X1, double Y1, double X2, double Y2, IReadOnlyList<GradientStop> Stops, Matrix Matrix) : Gradient(Stops, Matrix);

    /// <summary>From a small circle, which often is only a point, to a large one around it.</summary>
    internal sealed record Radial(double FocusX, double FocusY, double FocusRadius, double X, double Y, double Radius, IReadOnlyList<GradientStop> Stops, Matrix Matrix) : Gradient(Stops, Matrix);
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

    /// <summary>What a step counts that becomes a piece of its own in the file. Readers open about 40 of them inside each other, but far more clips.</summary>
    private const int DepthOfForm = 3;

    /// <summary>How deep steps are inside each other, counting this one and those of pictures inside the picture.</summary>
    public virtual int Depth => 1;

    public static int DepthOf(IReadOnlyList<DrawingStep> steps)
    {
        var most = 0;
        foreach (var step in steps) most = Math.Max(most, step.Depth);
        return most;
    }

    internal sealed record Fill(VectorPath Path, Paint Paint, bool EvenOdd) : DrawingStep;

    /// <summary>A line along a path. The matrix changes the path and the shape of the pen.</summary>
    internal sealed record Stroke(VectorPath Path, Paint Paint, Pen Pen, Matrix Matrix) : DrawingStep;

    /// <summary>Shows only what is inside a path.</summary>
    internal sealed record Clip(VectorPath Path, bool EvenOdd, IReadOnlyList<DrawingStep> Content) : DrawingStep
    {
        public override int Depth { get; } = 1 + DepthOf(Content);
    }

    /// <summary>Shows only what is where other steps draw something. Their colours do not matter.</summary>
    internal sealed record Mask(IReadOnlyList<DrawingStep> Shape, IReadOnlyList<DrawingStep> Content) : DrawingStep
    {
        public override int Depth { get; } = DepthOfForm + Math.Max(DepthOf(Shape), DepthOf(Content));
    }

    /// <summary>Several steps that fade together, as if they were one.</summary>
    internal sealed record Group(IReadOnlyList<DrawingStep> Content, double Opacity) : DrawingStep
    {
        public override int Depth { get; } = DepthOfForm + DepthOf(Content);
    }

    /// <summary>A text. Its letters are placed when it is drawn, because only then the fonts are known.</summary>
    internal sealed record Text(IReadOnlyList<TextSpan> Spans, IReadOnlyList<TextLength> Lengths, Matrix Matrix) : DrawingStep;

    /// <summary>A picture inside this one. The matrix places a square with sides of 1, whose top left corner is at 0, 0.</summary>
    internal sealed record Image(IPicture Picture, Matrix Matrix, double Opacity) : DrawingStep
    {
        public override int Depth => Picture is VectorPicture picture ? DepthOfForm + picture.Depth : 1;
    }
}
