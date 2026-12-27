using System.Globalization;

namespace Folikon.Core.Objects;

internal sealed class PdfInteger(long value) : PdfObject
{
    public long Value => value;

    internal override void WriteTo(PdfOutput output) => output.WriteToken(Format(value));

    internal static string Format(long value) => value.ToString(CultureInfo.InvariantCulture);
}

internal sealed class PdfReal : PdfObject
{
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
        return rounded == 0 ? "0" : rounded.ToString("0.#####", CultureInfo.InvariantCulture);
    }
}
