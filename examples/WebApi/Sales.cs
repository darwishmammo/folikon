namespace Examples;

public sealed record Sale(DateOnly Date, string Customer, string Article, int Quantity, decimal Price)
{
    public decimal Amount => Quantity * Price;
}

/// <summary>Where the numbers of the report come from.</summary>
public interface ISales
{
    IEnumerable<Sale> In(int year);

    string CommentOn(int year);
}

/// <summary>2,500 sales, made up by a simple formula. Yours come from a database.</summary>
public sealed class SampleSales : ISales
{
    private static readonly string[] Customers = ["Tischlerei Ackermann", "Zimmerei Böhm", "Metallbau Çelik", "Fensterbau Jäger", "Schreinerei Groß & Söhne", "Trockenbau Nováková", "Dachdeckerei Rößler"];
    private static readonly (string Name, decimal Price)[] Articles = [("Akkuschrauber 18 V", 189.00m), ("Holzschrauben 4,0 × 40 mm", 7.95m), ("Kreissägeblatt 190 mm", 34.50m), ("Sicherheitsschuhe S3", 79.90m), ("Wasserwaage 80 cm", 42.00m)];

    public IEnumerable<Sale> In(int year) => Enumerable.Range(0, 2500).Select(i =>
    {
        var (name, price) = Articles[i * 7 % Articles.Length];
        return new Sale(new DateOnly(year, 1, 2).AddDays(i * 363 / 2500), Customers[i * 5 % Customers.Length], name, 1 + i * 11 % 9, price);
    });

    public string CommentOn(int year) => "Der Umsatz war über das Jahr gleichmäßig verteilt. Bestellungen vom 31. Dezember stehen im Bericht des nächsten Jahres.";
}
