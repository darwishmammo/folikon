using System.Globalization;
using System.Text.RegularExpressions;

namespace Folikon.EInvoice;

/// <summary>
/// Discounts for paying early, in the form that XRechnung 3.0 demands (BR-DE-18): a line for programs in the payment terms, such
/// as #SKONTO#TAGE=14#PROZENT=2.00#. Version 4.0 will have elements of their own for them.
/// </summary>
internal static partial class Skonto
{
    /// <summary>Adds a line for each discount to the terms for people.</summary>
    /// <param name="terms">The terms, which can have such lines already.</param>
    /// <param name="invoiceDate">The day from which the days are counted.</param>
    /// <param name="earlyPayments">The discounts.</param>
    public static string? AddTo(string? terms, DateOnly invoiceDate, IReadOnlyList<EarlyPayment> earlyPayments)
    {
        IEnumerable<string> lines = [.. terms?.Split('\n').Select(Tidy) ?? [], .. earlyPayments.Select(e => string.Create(CultureInfo.InvariantCulture, $"#SKONTO#TAGE={e.Until.DayNumber - invoiceDate.DayNumber}#PROZENT={e.Discount * 100:0.00}#"))];
        var all = string.Join('\n', lines);
        // Every such line has to end with a line break, also the last one.
        return all.Length == 0 ? null : IsLine(lines.Last()) ? all + "\n" : all;
    }

    /// <summary>Whether a line has exactly the form that programs expect. Spaces at its end are removed before it is written.</summary>
    public static bool IsLine(string line) => Line().IsMatch(line.TrimEnd());

    private static string Tidy(string line) => IsLine(line) ? line.TrimEnd() : line;

    [GeneratedRegex(@"^#SKONTO#TAGE=[0-9]+#PROZENT=[0-9]+\.[0-9]{2}#(BASISBETRAG=-?[0-9]+\.[0-9]{2}#)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();
}
