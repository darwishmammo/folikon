using System.Globalization;
using System.Text;

namespace Folikon.Core.Formatting;

/// <summary>
/// Writes numbers, money and dates the way a country does. It brings its own data, because .NET has
/// none on small Linux images, and because documents must not depend on the machine's settings.
/// </summary>
internal sealed class CultureFormat
{
    private const int MaxDecimals = 28, GroupSize = 3;
    private const char NoBreakSpace = '\u00A0';

    /// <summary>
    /// The decimals of currencies in ISO 4217 where they are not 2. CLDR has other values, but those leave out
    /// decimals that are not zero, and an invoice must never hide part of an amount.
    /// </summary>
    private static readonly Dictionary<string, int> CurrencyDecimals = new(StringComparer.Ordinal)
    {
        ["BIF"] = 0, ["CLP"] = 0, ["DJF"] = 0, ["GNF"] = 0, ["ISK"] = 0, ["JPY"] = 0, ["KMF"] = 0, ["KRW"] = 0, ["PYG"] = 0, ["RWF"] = 0, ["UGX"] = 0,
        ["VND"] = 0, ["VUV"] = 0, ["XAF"] = 0, ["XOF"] = 0, ["XPF"] = 0, ["BHD"] = 3, ["IQD"] = 3, ["JOD"] = 3, ["KWD"] = 3, ["LYD"] = 3, ["OMR"] = 3, ["TND"] = 3,
    };

    private readonly CultureData _data;
    private readonly string[] _months;
    private readonly Dictionary<string, string> _currencies;

    private CultureFormat(CultureData data)
    {
        _data = data;
        _months = data.Months.Split('|');
        _currencies = data.Currencies.Split('|').Select(c => c.Split('=')).ToDictionary(c => c[0], c => c[1], StringComparer.Ordinal);
    }

    public static IReadOnlyList<string> Supported { get; } = [.. CultureData.All.Select(c => c.Name)];

    public string Name => _data.Name;

    /// <summary>The language alone, such as "de".</summary>
    public string Language => _data.Name[..2];

    /// <summary>Currencies that this country writes with a sign of their own. All others are written with their code.</summary>
    internal IEnumerable<string> KnownCurrencies => _currencies.Keys;

    /// <summary>Finds a culture such as "de-DE". A language alone means its largest country in Europe.</summary>
    public static CultureFormat Get(string name)
    {
        var data = CultureData.All.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? CultureData.All.FirstOrDefault(c => c.Name.Equals(MainCountry(name), StringComparison.OrdinalIgnoreCase));
        return data is not null
            ? new(data)
            : throw new DocumentException($"Folikon has no number and date formats for the culture '{name}'. Use one of these: {string.Join(", ", Supported)}.");
    }

    private static string MainCountry(string language) => language.ToLowerInvariant() switch
    {
        // Dates in the American order would be misread in Europe.
        "en" => "en-GB",
        "da" => "da-DK",
        "cs" => "cs-CZ",
        "el" => "el-GR",
        "et" => "et-EE",
        "ga" => "ga-IE",
        "nb" or "no" => "nb-NO",
        "sl" => "sl-SI",
        "sv" => "sv-SE",
        var other => $"{other}-{other}",
    };

    /// <summary>A number with all the decimals it has.</summary>
    public string Number(decimal value) => Number(value, DecimalsOf(value));

    /// <summary>A number with a fixed number of decimals, rounded half away from zero.</summary>
    public string Number(decimal value, int decimals)
    {
        var (isNegative, digits) = Digits(value, decimals, _data.Group);
        return isNegative ? _data.Minus + digits : digits;
    }

    /// <summary>A number with all its decimals and without groups, for values whose meaning is not known.</summary>
    public string Plain(decimal value) => value.ToString(CultureInfo.InvariantCulture)
        .Replace(".", _data.Decimal, StringComparison.Ordinal).Replace("-", _data.Minus, StringComparison.Ordinal);

    /// <summary>An amount of money, with the decimals that its currency has.</summary>
    /// <param name="value">The amount.</param>
    /// <param name="currency">The code from ISO 4217, such as "EUR".</param>
    public string Money(decimal value, string currency) => Money(value, currency, DecimalsIn(currency));

    /// <summary>The decimals of a currency in ISO 4217.</summary>
    public static int DecimalsIn(string currency)
    {
        CheckCurrency(currency);
        return CurrencyDecimals.GetValueOrDefault(currency, 2);
    }

    /// <summary>An amount of money with other decimals than usual, such as a price for one of a thousand pieces.</summary>
    public string Money(decimal value, string currency, int decimals)
    {
        CheckCurrency(currency);
        var (isNegative, digits) = Digits(value, decimals, _data.MoneyGroup);
        var symbol = _currencies.GetValueOrDefault(currency, currency);
        var pattern = isNegative ? _data.NegativeMoney : _data.Money;

        var place = pattern.IndexOf('¤', StringComparison.Ordinal);
        // Letters need a space between them and a digit: "SEK 5", but "€5".
        var before = place > 0 && pattern[place - 1] == 'n' && !char.IsSymbol(symbol[0]) ? NoBreakSpace.ToString() : "";
        var after = place + 1 < pattern.Length && pattern[place + 1] == 'n' && !char.IsSymbol(symbol[^1]) ? NoBreakSpace.ToString() : "";
        return Fill(pattern[..place], digits) + before + symbol + after + Fill(pattern[(place + 1)..], digits);
    }

    /// <summary>Checks that something is a currency code.</summary>
    internal static void CheckCurrency(string currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        if (currency.Length != 3 || !currency.All(char.IsAsciiLetterUpper))
            throw new DocumentException($"'{currency}' is not a currency code. Use the three capital letters from ISO 4217, such as \"EUR\" or \"SEK\".");
    }

    /// <summary>A fraction as a percentage with all the decimals it has: 0.055 is 5,5 %.</summary>
    public string Percent(decimal fraction) => Percent(fraction, DecimalsOf(fraction * 100));

    /// <summary>A fraction as a percentage: 0.19 is 19 %.</summary>
    public string Percent(decimal fraction, int decimals)
    {
        var (isNegative, digits) = Digits(fraction * 100, decimals, _data.Group);
        return Fill(isNegative ? _data.NegativePercent : _data.Percent, digits);
    }

    /// <summary>A date in numbers, always with a four-digit year. Lines do not end inside it, also where countries write spaces.</summary>
    public string Date(DateOnly date) => Format(_data.ShortDate, date).Replace(' ', NoBreakSpace);

    /// <summary>A date with the name of the month.</summary>
    public string LongDate(DateOnly date) => Format(_data.LongDate, date);

    private string Fill(string pattern, string digits) =>
        pattern.Replace("-", _data.Minus, StringComparison.Ordinal).Replace("n", digits, StringComparison.Ordinal);

    /// <summary>The decimals of a number without zeros at the end: 2 for 1.250.</summary>
    private static int DecimalsOf(decimal value)
    {
        // Dividing by 1 with as many decimals as possible removes the zeros.
        return (value / 1.0000000000000000000000000000m).Scale;
    }

    /// <summary>Checks that a number can have so many decimals.</summary>
    internal static void CheckDecimals(int decimals)
    {
        if (decimals is < 0 or > MaxDecimals) throw new ArgumentOutOfRangeException(nameof(decimals), decimals, $"A number can have 0 to {MaxDecimals} decimals.");
    }

    private (bool IsNegative, string Digits) Digits(decimal value, int decimals, string group)
    {
        CheckDecimals(decimals);
        var rounded = Math.Round(value, decimals, MidpointRounding.AwayFromZero);
        var parts = Math.Abs(rounded).ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture).Split('.');

        // Always in groups of three, as .NET does. Some countries write 1234 without a group, but then columns do not line up.
        var digits = new StringBuilder(parts[0]);
        for (var i = digits.Length - GroupSize; i > 0; i -= GroupSize) digits.Insert(i, group);
        if (parts.Length > 1) digits.Append(_data.Decimal).Append(parts[1]);
        return (rounded < 0, digits.ToString());
    }

    /// <summary>Fills in a CLDR pattern: d and dd, M, MM and MMMM, any number of y, and fixed text in quotes.</summary>
    private string Format(string pattern, DateOnly date)
    {
        var result = new StringBuilder();
        for (var i = 0; i < pattern.Length;)
        {
            if (pattern[i] == '\'')
            {
                var end = pattern.IndexOf('\'', i + 1);
                result.Append(pattern, i + 1, end - i - 1);
                i = end + 1;
                continue;
            }
            var length = 1;
            while (i + length < pattern.Length && pattern[i + length] == pattern[i]) length++;
            switch (pattern[i])
            {
                case 'd': Append(date.Day, length); break;
                case 'M' when length == 4: result.Append(_months[date.Month - 1]); break;
                case 'M': Append(date.Month, length); break;
                case 'y': Append(date.Year, 4); break;
                default: result.Append(pattern, i, length); break;
            }
            i += length;
        }
        return result.ToString();

        void Append(int number, int digits) => result.Append(number.ToString("D" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));
    }
}
