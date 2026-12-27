using Folikon.Core.Formatting;

namespace Folikon;

/// <summary>Writes numbers, money and dates the way the document's country does.</summary>
public sealed class Formats
{
    private readonly CultureFormat _culture;

    internal Formats(CultureFormat culture) => _culture = culture;

    /// <summary>A number with a fixed number of decimals, such as "1.234,50".</summary>
    /// <param name="value">The number. It is rounded half away from zero.</param>
    /// <param name="decimals">How many decimals to show.</param>
    public string Number(decimal value, int decimals) => _culture.Number(value, decimals);

    /// <summary>An amount of money, such as "1.234,50 €".</summary>
    /// <param name="value">The amount. It is rounded to the decimals of the currency.</param>
    /// <param name="currency">The code from ISO 4217, such as "EUR".</param>
    public string Money(decimal value, string currency) => _culture.Money(value, currency);

    /// <summary>A fraction as a percentage: 0.19 gives "19 %".</summary>
    /// <param name="fraction">The fraction.</param>
    /// <param name="decimals">How many decimals to show.</param>
    public string Percent(decimal fraction, int decimals = 0) => _culture.Percent(fraction, decimals);

    /// <summary>A date in numbers, such as "31.01.2027".</summary>
    /// <param name="date">The date.</param>
    public string Date(DateOnly date) => _culture.Date(date);

    /// <summary>A date with the name of the month, such as "31. Januar 2027".</summary>
    /// <param name="date">The date.</param>
    public string LongDate(DateOnly date) => _culture.LongDate(date);
}
