using Folikon.Core.Formatting;

namespace Folikon;

/// <summary>Writes numbers, money and dates the way the document's country does.</summary>
public sealed class Formats
{
    private readonly CultureFormat _culture;

    internal Formats(CultureFormat culture) => _culture = culture;

    /// <summary>The formats of a country, without a document.</summary>
    /// <param name="culture">A language and country, such as "de-DE" or "fr-BE".</param>
    /// <exception cref="DocumentException">The culture is not known. The message lists all of them.</exception>
    public static Formats For(string culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        return new(CultureFormat.Get(culture));
    }

    /// <summary>How many decimals amounts in a currency have, such as 2 for EUR and 0 for JPY.</summary>
    /// <param name="currency">The code from ISO 4217, such as "EUR".</param>
    public int Decimals(string currency) => CultureFormat.DecimalsIn(currency);

    /// <summary>A number with all the decimals it has, such as "1.234,5".</summary>
    /// <param name="value">The number.</param>
    public string Number(decimal value) => _culture.Number(value);

    /// <summary>A number with a fixed number of decimals, such as "1.234,50".</summary>
    /// <param name="value">The number. It is rounded half away from zero.</param>
    /// <param name="decimals">How many decimals to show.</param>
    public string Number(decimal value, int decimals) => _culture.Number(value, decimals);

    /// <summary>An amount of money, such as "1.234,50 €".</summary>
    /// <param name="value">The amount. It is rounded to the decimals of the currency.</param>
    /// <param name="currency">The code from ISO 4217, such as "EUR".</param>
    public string Money(decimal value, string currency) => _culture.Money(value, currency);

    /// <summary>An amount of money with other decimals than usual, such as "0,0235 €" for the price of a screw.</summary>
    /// <param name="value">The amount. It is rounded half away from zero.</param>
    /// <param name="currency">The code from ISO 4217, such as "EUR".</param>
    /// <param name="decimals">How many decimals to show.</param>
    public string Money(decimal value, string currency, int decimals) => _culture.Money(value, currency, decimals);

    /// <summary>A fraction as a percentage with all the decimals it has: 0.19 gives "19 %" and 0.055 gives "5,5 %".</summary>
    /// <param name="fraction">The fraction.</param>
    public string Percent(decimal fraction) => _culture.Percent(fraction);

    /// <summary>A fraction as a percentage with a fixed number of decimals.</summary>
    /// <param name="fraction">The fraction. The percentage is rounded half away from zero.</param>
    /// <param name="decimals">How many decimals to show.</param>
    public string Percent(decimal fraction, int decimals) => _culture.Percent(fraction, decimals);

    /// <summary>A date in numbers, such as "31.01.2027".</summary>
    /// <param name="date">The date.</param>
    public string Date(DateOnly date) => _culture.Date(date);

    /// <summary>A date with the name of the month, such as "31. Januar 2027".</summary>
    /// <param name="date">The date.</param>
    public string LongDate(DateOnly date) => _culture.LongDate(date);
}
