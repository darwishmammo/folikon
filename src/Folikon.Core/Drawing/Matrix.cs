namespace Folikon.Core.Drawing;

internal readonly record struct Point(double X, double Y);

/// <summary>Moves, turns and scales points: x becomes A·x + C·y + E, and y becomes B·x + D·y + F.</summary>
internal readonly record struct Matrix(double A, double B, double C, double D, double E, double F)
{
    public static Matrix Identity { get; } = new(1, 0, 0, 1, 0, 0);

    public double Determinant => A * D - B * C;

    /// <summary>False if areas become lines or points, or if numbers are too large to be drawn.</summary>
    public bool IsUsable => Math.Abs(Determinant) is > 1e-18 and < 1e18 && Math.Abs(E) < 1e15 && Math.Abs(F) < 1e15;

    /// <summary>True if circles stay circles. Pens then keep their shape and only change their width.</summary>
    public bool KeepsShapes
    {
        get
        {
            var tolerance = 1e-6 * (Math.Abs(A) + Math.Abs(B) + Math.Abs(C) + Math.Abs(D));
            return Math.Abs(A - D) <= tolerance && Math.Abs(B + C) <= tolerance || Math.Abs(A + D) <= tolerance && Math.Abs(B - C) <= tolerance;
        }
    }

    /// <summary>How much longer lines become, on average over all directions.</summary>
    public double Scale => Math.Sqrt(Math.Abs(Determinant));

    public static Matrix Translate(double x, double y) => new(1, 0, 0, 1, x, y);

    public static Matrix Scaling(double x, double y) => new(x, 0, 0, y, 0, 0);

    /// <summary>First this matrix, then the other one.</summary>
    public Matrix Then(Matrix next) => new(
        A * next.A + B * next.C, A * next.B + B * next.D,
        C * next.A + D * next.C, C * next.B + D * next.D,
        E * next.A + F * next.C + next.E, E * next.B + F * next.D + next.F);

    public Point Apply(Point p) => new(A * p.X + C * p.Y + E, B * p.X + D * p.Y + F);

    public Matrix Inverse()
    {
        var d = Determinant;
        return new(D / d, -B / d, -C / d, A / d, (C * F - D * E) / d, (B * E - A * F) / d);
    }
}
