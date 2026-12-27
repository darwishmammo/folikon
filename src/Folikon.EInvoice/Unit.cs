namespace Folikon.EInvoice;

/// <summary>What the quantity of a line counts.</summary>
public sealed record Unit
{
    private readonly string _de, _dePlural, _fr, _frPlural, _en, _enPlural;

    private Unit(string code, string de, string dePlural, string fr, string frPlural, string en, string enPlural) =>
        (Code, _de, _dePlural, _fr, _frPlural, _en, _enPlural) = (code, de, dePlural, fr, frPlural, en, enPlural);

    private Unit(string code, string label) : this(code, label, label, label, label, label, label) { }

    /// <summary>Single things that can be counted.</summary>
    public static Unit Piece { get; } = new("H87", "Stück", "Stück", "pièce", "pièces", "piece", "pieces");

    /// <summary>Packs.</summary>
    public static Unit Pack { get; } = new("XPK", "Pack", "Pack", "paquet", "paquets", "pack", "packs");

    /// <summary>Sets of things that belong together.</summary>
    public static Unit Set { get; } = new("SET", "Satz", "Sätze", "jeu", "jeux", "set", "sets");

    /// <summary>Pairs.</summary>
    public static Unit Pair { get; } = new("PR", "Paar", "Paar", "paire", "paires", "pair", "pairs");

    /// <summary>A price for everything together, whatever it takes.</summary>
    public static Unit LumpSum { get; } = new("LS", "Pausch.", "Pausch.", "forfait", "forfaits", "lump sum", "lump sums");

    /// <summary>Minutes.</summary>
    public static Unit Minute { get; } = new("MIN", "Min.", "Min.", "min", "min", "min", "min");

    /// <summary>Hours.</summary>
    public static Unit Hour { get; } = new("HUR", "Std.", "Std.", "h", "h", "h", "h");

    /// <summary>Days.</summary>
    public static Unit Day { get; } = new("DAY", "Tag", "Tage", "jour", "jours", "day", "days");

    /// <summary>Weeks.</summary>
    public static Unit Week { get; } = new("WEE", "Woche", "Wochen", "semaine", "semaines", "week", "weeks");

    /// <summary>Months.</summary>
    public static Unit Month { get; } = new("MON", "Monat", "Monate", "mois", "mois", "month", "months");

    /// <summary>Years.</summary>
    public static Unit Year { get; } = new("ANN", "Jahr", "Jahre", "an", "ans", "year", "years");

    /// <summary>Grams.</summary>
    public static Unit Gram { get; } = new("GRM", "g");

    /// <summary>Kilograms.</summary>
    public static Unit Kilogram { get; } = new("KGM", "kg");

    /// <summary>Tonnes of 1,000 kilograms.</summary>
    public static Unit Tonne { get; } = new("TNE", "t");

    /// <summary>Metres.</summary>
    public static Unit Metre { get; } = new("MTR", "m");

    /// <summary>Kilometres.</summary>
    public static Unit Kilometre { get; } = new("KMT", "km");

    /// <summary>Square metres.</summary>
    public static Unit SquareMetre { get; } = new("MTK", "m²");

    /// <summary>Cubic metres.</summary>
    public static Unit CubicMetre { get; } = new("MTQ", "m³");

    /// <summary>Litres.</summary>
    public static Unit Litre { get; } = new("LTR", "l");

    /// <summary>Kilowatt hours.</summary>
    public static Unit KilowattHour { get; } = new("KWH", "kWh");

    /// <summary>The code from UN/ECE Recommendation 20 or 21 (BT-130).</summary>
    public string Code { get; }

    /// <summary>Any other unit from UN/ECE Recommendation 20 or 21.</summary>
    /// <param name="code">The code, such as "CMT".</param>
    /// <param name="label">What the reader of the invoice sees, such as "cm".</param>
    public static Unit Other(string code, string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        var tidy = Given.Code(code, nameof(code));
        return string.IsNullOrWhiteSpace(label)
            ? throw new ArgumentException($"The unit '{tidy}' needs a label, because people do not know the codes. Write what they should read, such as \"cm\".", nameof(label))
            : new(tidy, label.Trim());
    }

    /// <summary>The unit as people write it after a number.</summary>
    /// <param name="language">"de", "fr" or "en".</param>
    /// <param name="quantity">The number, which decides between "day" and "days".</param>
    internal string LabelIn(string language, decimal quantity) => language switch
    {
        "de" => Math.Abs(quantity) == 1 ? _de : _dePlural,
        "fr" => Math.Abs(quantity) < 2 ? _fr : _frPlural,
        _ => Math.Abs(quantity) == 1 ? _en : _enPlural,
    };
}
