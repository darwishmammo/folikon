namespace Folikon;

/// <summary>A distance on paper. Numbers without a unit are points; there are 72 points in an inch.</summary>
/// <param name="Points">The distance in points.</param>
/// <example><code>Length margin = 20.Mm, line = 1.5.Pt, page = 8.5.Inch;</code></example>
public readonly record struct Length(double Points)
{
    /// <summary>Converts a number of points.</summary>
    /// <param name="points">The distance in points.</param>
    public static implicit operator Length(double points) => new(points);

    /// <summary>Adds two distances.</summary>
    /// <param name="a">The first distance.</param>
    /// <param name="b">The second distance.</param>
    public static Length operator +(Length a, Length b) => new(a.Points + b.Points);

    /// <summary>Subtracts a distance from another.</summary>
    /// <param name="a">The first distance.</param>
    /// <param name="b">The distance to subtract.</param>
    public static Length operator -(Length a, Length b) => new(a.Points - b.Points);

    /// <summary>Multiplies a distance.</summary>
    /// <param name="factor">How many times.</param>
    /// <param name="length">The distance.</param>
    public static Length operator *(double factor, Length length) => new(factor * length.Points);

    internal double NotNegative(string name) => double.IsFinite(Points) && Points >= 0
        ? Points
        : throw new ArgumentOutOfRangeException(name, Points, "This distance must be a finite number that is not negative.");
}

/// <summary>Units for numbers, such as <c>20.Mm</c>.</summary>
public static class LengthUnits
{
    private const double PointsPerInch = 72, MmPerInch = 25.4;

    /// <summary>Units for whole numbers.</summary>
    /// <param name="value">The number.</param>
    extension(int value)
    {
        /// <summary>Millimetres.</summary>
        public Length Mm => ((double)value).Mm;

        /// <summary>Centimetres.</summary>
        public Length Cm => ((double)value).Cm;

        /// <summary>Inches.</summary>
        public Length Inch => ((double)value).Inch;

        /// <summary>Points, 1/72 of an inch.</summary>
        public Length Pt => ((double)value).Pt;
    }

    /// <summary>Units for numbers with decimals.</summary>
    /// <param name="value">The number.</param>
    extension(double value)
    {
        /// <summary>Millimetres.</summary>
        public Length Mm => new(value * PointsPerInch / MmPerInch);

        /// <summary>Centimetres.</summary>
        public Length Cm => new(value * 10 * PointsPerInch / MmPerInch);

        /// <summary>Inches.</summary>
        public Length Inch => new(value * PointsPerInch);

        /// <summary>Points, 1/72 of an inch.</summary>
        public Length Pt => new(value);
    }
}
