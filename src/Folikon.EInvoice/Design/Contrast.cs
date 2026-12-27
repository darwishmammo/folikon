namespace Folikon.EInvoice.Design;

/// <summary>Chooses colours that people with weak eyesight can tell apart, by the rules of WCAG 2.</summary>
internal static class Contrast
{
    /// <summary>What WCAG asks for ordinary text (level AA).</summary>
    private const double Enough = 4.5;

    private static readonly Color Dark = Color.FromHex("#101828"), White = new(255, 255, 255);

    /// <summary>A colour for text if it can be read on a background, or else a dark one.</summary>
    public static Color Readable(Color wanted, Color background) => Between(wanted, background) >= Enough ? wanted : OnTop(background, Dark);

    /// <summary>White or dark, whichever can be read. White is used if both can.</summary>
    public static Color On(Color background) => OnTop(background, White);

    /// <summary>A mixture of two colours.</summary>
    /// <param name="color">The first colour.</param>
    /// <param name="other">The second colour.</param>
    /// <param name="share">The share of the first colour, from 0 to 1.</param>
    public static Color Mix(Color color, Color other, double share)
    {
        return new(Part(color.R, other.R), Part(color.G, other.G), Part(color.B, other.B));

        byte Part(byte a, byte b) => (byte)Math.Round(a * share + b * (1 - share), MidpointRounding.AwayFromZero);
    }

    private static Color OnTop(Color background, Color first) =>
        Between(first, background) >= Enough || Between(first, background) >= Between(first == White ? Dark : White, background) ? first : first == White ? Dark : White;

    private static double Between(Color a, Color b)
    {
        var (first, second) = (Luminance(a), Luminance(b));
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    private static double Luminance(Color color)
    {
        return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);

        static double Linear(byte part)
        {
            var value = part / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }
    }
}
