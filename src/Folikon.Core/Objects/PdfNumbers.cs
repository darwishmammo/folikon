using System.Globalization;

namespace Folikon.Core.Objects;

internal sealed class PdfInteger(long value) : PdfObject
{
    public long Value => value;

    internal override void WriteTo(PdfOutput output) => output.WriteToken(Format(value));

    internal static string Format(long value) => value.ToString(CultureInfo.InvariantCulture);
}

/// <summary>A number in a matrix. Large pictures multiply its error, so it keeps nine digits, also after many zeros.</summary>
internal sealed class PdfPrecise(double value) : PdfObject
{
    private const int Digits = 9, MostDecimals = 15;

    internal override void WriteTo(PdfOutput output)
    {
        if (!double.IsFinite(value)) throw new InvalidOperationException("A PDF number must be finite.");
        var decimals = value == 0 ? 0 : Math.Clamp(Digits - 1 - (int)Math.Floor(Math.Log10(Math.Abs(value))), 0, MostDecimals);
        var rounded = Math.Round(value, decimals);
        output.WriteToken(rounded == 0 ? "0" : rounded.ToString(Math.Abs(rounded) > PdfReal.LargestInteger ? "0.0" : "0.###############", CultureInfo.InvariantCulture));
    }
}

internal sealed class PdfReal : PdfObject
{
    /// <summary>PDF/A allows larger numbers only with a decimal point, because they do not fit into 32 bits.</summary>
    internal const double LargestInteger = int.MaxValue;

    public PdfReal(double value)
    {
        if (!double.IsFinite(value))
            throw new ArgumentOutOfRangeException(nameof(value), value, "A PDF number must be finite.");
        Value = value;
    }

    public double Value { get; }

    internal override void WriteTo(PdfOutput output) => output.WriteToken(Format(Value));

    /// <summary>At most five decimals, never an exponent and never "-0".</summary>
    internal static string Format(double value)
    {
        var rounded = Math.Round(value, 5);
        return rounded == 0 ? "0" : rounded.ToString(Math.Abs(rounded) > LargestInteger ? "0.0####" : "0.#####", CultureInfo.InvariantCulture);
    }
}
