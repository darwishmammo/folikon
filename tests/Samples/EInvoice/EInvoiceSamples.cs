using Folikon.EInvoice;

namespace Folikon.Samples;

/// <summary>Electronic invoices. The companies and numbers are made up.</summary>
internal static class EInvoiceSamples
{
    private static readonly Vat Full = Vat.Standard(0.19m), Reduced = Vat.Standard(0.07m);

    /// <summary>One page, two rates, a discount on a line and one for paying early.</summary>
    public static Invoice German() => new()
    {
        Number = "2026-117",
        Date = new(2026, 12, 28),
        Culture = "de-DE",
        Seller = new()
        {
            Name = "Muster Werkzeug GmbH",
            Address = new("Industriestraße 12", "50667", "Köln", "DE"),
            VatId = "DE123456789",
            LegalInformation = "Geschäftsführung: Anna Muster\nAmtsgericht Köln, HRB 12345",
            Phone = "+49 221 555 010",
            Email = "rechnung@muster.example",
        },
        Buyer = new()
        {
            Name = "Schreinerei Groß & Söhne",
            ContactName = "Frau Jäger",
            Address = new("Lindenallee 8", "10115", "Berlin", "DE"),
            VatId = "DE987654321",
            Number = "K-10482",
        },
        DeliveryDate = new(2026, 12, 21),
        References = new() { Order = "B-2026-88" },
        Lines =
        [
            new("Akku-Bohrschrauber BS 18", 2, Unit.Piece, 189.00m, Full)
            {
                Description = "Seriennummer 4711-0815, mit zwei Akkus und Koffer",
                Discounts = [Adjustment.Percent(0.10m, "Rabatt")],
            },
            new("Holzschrauben 4,0 × 40 mm, verzinkt", 12, Unit.Pack, 12.90m, Full),
            new("Schleifpapier, Körnung 120", 50, Unit.Piece, 0.85m, Full),
            new("Fachbuch „Moderne Tischverbindungen“", 1, Unit.Piece, 34.90m, Reduced),
            new("Leimholzplatte Buche, geölt", 3, Unit.Piece, 89.50m, Full) { Description = "200 × 60 cm, Zuschnitt nach Ihrer Zeichnung, Kanten gerundet" },
            new("Montage vor Ort", 4.5m, Unit.Hour, 58.00m, Full) { Description = "am 21.12.2026, zwei Personen" },
            new("Lieferung", 1, Unit.LumpSum, 45.00m, Full),
        ],
        Payment = new()
        {
            DueDate = new(2027, 1, 27),
            EarlyPayments = [new(new(2027, 1, 7), 0.02m)],
            Iban = "DE89 3704 0044 0532 0130 00",
            Bic = "MUSTDEFFXXX",
        },
    };

    /// <summary>The seller collects the money from the buyer's account.</summary>
    public static Invoice DirectDebit() => German() with
    {
        Payment = new() { DueDate = new(2027, 1, 27), DirectDebit = new("M-10482-1", "DE98 ZZZ 0999 9999 999") { Iban = "DE89 3704 0044 0532 0130 00" } },
    };

    /// <summary>The seller charges the buyer's card. In English.</summary>
    public static Invoice Card() => German() with { Culture = "en-IE", Payment = new() { DueDate = new(2027, 1, 4), Card = new("1234") { Holder = "Erika Muster" } } };

    /// <summary>As in a web shop: the card was charged before the invoice was written. In French.</summary>
    public static Invoice PaidByCard()
    {
        var invoice = German();
        return invoice with { Culture = "fr-FR", Prepaid = invoice.GetTotals().Gross, Payment = new() { Card = new("1234") } };
    }

    /// <summary>To a German authority: with everything that an XRechnung needs, one discount for paying early, and two supporting documents.</summary>
    public static Invoice Authority() => new()
    {
        Number = "2026-118",
        Date = new(2026, 12, 28),
        Culture = "de-DE",
        Seller = new()
        {
            Name = "Muster Werkzeug GmbH",
            Address = new("Industriestraße 12", "50667", "Köln", "DE"),
            VatId = "DE123456789",
            ContactName = "Anna Muster",
            Phone = "+49 221 555 010",
            Email = "rechnung@muster.example",
            ElectronicAddress = ElectronicAddress.Email("rechnung@muster.example"),
        },
        Buyer = new()
        {
            Name = "Stadt Beispielhausen",
            Address = new("Rathausplatz 1", "12345", "Beispielhausen", "DE"),
            ElectronicAddress = ElectronicAddress.LeitwegId("04011000-1234512345-06"),
        },
        References = new() { Buyer = "04011000-1234512345-06" },
        DeliveryDate = new(2026, 12, 21),
        Lines = [new("Beratung vor Ort", 12, Unit.Hour, 80.00m, Full), new("Fachbuch „Moderne Werkstätten“", 1, Unit.Piece, 34.90m, Reduced)],
        Payment = new() { DueDate = new(2027, 1, 27), EarlyPayments = [new(new(2027, 1, 7), 0.02m)], Iban = "DE89 3704 0044 0532 0130 00" },
        SupportingDocuments = [new("Stundenzettel.csv", "Datum;Stunden\n21.12.2026;12\n"u8.ToArray(), "Stunden im Dezember"), new("Foto.png", OnePixel)],
    };

    /// <summary>The smallest picture that every program can read.</summary>
    private static readonly byte[] OnePixel = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    /// <summary>Several pages, four rates, a discount and a charge on everything, and a deposit.</summary>
    public static Invoice French(int lines = 300)
    {
        (string Name, string? Description, Unit Unit, decimal Price, decimal Rate)[] products =
        [
            ("Café moulu « Pur arabica », 1 kg", "Torréfaction lente, Éthiopie et Colombie", Unit.Pack, 18.40m, 0.055m),
            ("Tasses à expresso, porcelaine blanche", null, Unit.Set, 42.00m, 0.20m),
            ("Entretien de la machine à café", "Déplacement compris", Unit.LumpSum, 95.00m, 0.20m),
            ("Repas servis lors de la formation", null, Unit.Piece, 16.50m, 0.10m),
            ("Abonnement au journal « Le Matin »", null, Unit.Month, 27.90m, 0.021m),
            ("Sirop de violette", null, Unit.Litre, 7.35m, 0.055m),
        ];
        return new()
        {
            Number = "2026-0342",
            Date = new(2026, 12, 28),
            Culture = "fr-FR",
            Seller = new()
            {
                Name = "Atelier Dupré SARL",
                Address = new("14, rue de l’Église", "69002", "Lyon", "FR"),
                VatId = "FR32123456789",
                CompanyId = CompanyId.Siren("123 456 789"),
                ElectronicAddress = ElectronicAddress.French("123456789"),
                LegalInformation = "SARL au capital de 10 000 €\nRCS Lyon 123 456 789",
                Phone = "+33 4 55 55 01 01",
                Email = "facturation@dupre.example",
            },
            Buyer = new()
            {
                Name = "Café des Écoles SAS",
                ContactName = "Mme Lefèvre",
                Address = new("3, place d’Armes", "31000", "Toulouse", "FR"),
                VatId = "FR76987654321",
                CompanyId = CompanyId.Siren("987654321"),
                ElectronicAddress = ElectronicAddress.French("987654321"),
                Number = "C-2087",
            },
            Period = new(new(2026, 12, 1), new(2026, 12, 23)),
            References = new() { Order = "CDE-7714", Contract = "Cadre 2026/12" },
            Lines = [.. Enumerable.Range(0, lines).Select(i => (i, p: products[i % products.Length])).Select(x =>
                new InvoiceLine(x.p.Name, x.i % 7 == 4 ? 2.5m : 1 + x.i * 5 % 24, x.p.Unit, x.p.Price, Vat.Standard(x.p.Rate)) { Description = x.p.Description })],
            Discounts = [Adjustment.Percent(0.03m, "Remise fidélité")],
            Charges = [Adjustment.Fixed(38.50m, "Frais de port", Vat.Standard(0.20m))],
            Prepaid = 500,
            Payment = new() { DueDate = new(2027, 1, 27), Iban = "FR76 3000 6000 0112 3456 7890 189", Bic = "AGRIFRPP" },
            France = new() { Sale = FrenchSale.Mixed, LatePaymentPenalties = "Pénalités de retard : trois fois le taux d’intérêt légal." },
        };
    }

    /// <summary>To another EU country without VAT, which the buyer has to pay.</summary>
    public static Invoice EnglishCreditNote() => new()
    {
        Kind = InvoiceKind.CreditNote,
        Number = "CN-2026-041",
        Date = new(2026, 12, 28),
        Culture = "en-IE",
        Seller = new()
        {
            Name = "Liffey Software Ltd",
            Address = new("27 Harbour Road", "D01 AB12", "Dublin", "IE"),
            VatId = "IE1234567FA",
            ContactName = "Accounts",
            Email = "accounts@liffey.example",
        },
        Buyer = new() { Name = "Molen & Zonen B.V.", Address = new("Oudegracht 118", "3511 AX", "Utrecht", "NL"), VatId = "NL123456789B01" },
        Period = new(new(2026, 11, 1), new(2026, 11, 30)),
        PrecedingInvoices = [new("2026-1187", new(2026, 11, 30))],
        Lines =
        [
            new("Software support, November 2026", 12, Unit.Hour, 95.00m, Vat.ReverseCharge),
            new("On-site training", 2, Unit.Day, 780.00m, Vat.ReverseCharge) { Discounts = [Adjustment.Percent(0.10m, "partner discount")] },
        ],
        Payment = new() { Terms = "We will transfer this amount to your account by 15 January 2027." },
    };

    /// <summary>Has a value for everything that an invoice can contain, except what belongs to France or excludes something else.</summary>
    public static Invoice Everything() => German() with
    {
        Number = "R/2026-999",
        Currency = "SEK",
        Seller = new()
        {
            Name = "Verkäufer AG",
            Address = new("Hafenweg 1", "20457", "Hamburg", "DE") { Line2 = "Speicher B", Line3 = "4. Stock", Region = "Freie und Hansestadt" },
            VatId = "DE111222333",
            TaxNumber = "22/815/08154",
            CompanyId = new("DE-HRB-98765"),
            Number = "L-5501",
            ElectronicAddress = ElectronicAddress.Email("eingang@verkaeufer.example"),
            ContactName = "Buchhaltung",
            Phone = "+49 40 555 0199",
            Email = "fragen@verkaeufer.example",
            LegalInformation = "Vorstand: Bo Meier\nAmtsgericht Hamburg",
        },
        Buyer = new()
        {
            Name = "Käufer Österreich GmbH",
            Address = new("Ringstraße 9", "1010", "Wien", "AT") { Line2 = "Stiege 3", Line3 = "Tür 14", Region = "Innere Stadt" },
            VatId = "ATU12345678",
            CompanyId = new("FN 445566x", "0240"),
            Number = "K-777",
            ElectronicAddress = new("9915:b", "9915"),
            ContactName = "Einkauf",
            Phone = "+43 1 555 0142",
            Email = "einkauf@kaeufer.example",
        },
        DeliveryDate = new(2026, 11, 18),
        Period = new(new(2026, 11, 2), new(2026, 11, 29)),
        DeliveryPlace = new(new("Lagerstraße 77", "5020", "Salzburg", "AT") { Line2 = "Halle 6", Line3 = "Rampe 2", Region = "Land Salzburg" }) { Name = "Außenlager Süd" },
        References = new() { Buyer = "KST-4400", Order = "PO-31415", SalesOrder = "AB-27182", Contract = "RV-16180", Project = "Neubau West", DeliveryNote = "LS-14142" },
        PrecedingInvoices = [new("2026-871", new(2026, 10, 5)), new("2026-902")],
        Notes = [new("Bitte beachten Sie unsere neue Anschrift."), new("Es bestehen Rabattvereinbarungen.", "AAK")],
        SupportingDocuments = [new("Stundennachweis.csv", "Datum;Stunden\n18.11.2026;1,75\n"u8.ToArray(), "Stunden im November")],
        Lines =
        [
            new("Unterlegscheibe M8", 1250, Unit.Piece, 2.9875m, Full)
            {
                PriceQuantity = 100,
                Description = "Edelstahl A2",
                Note = "Restmenge folgt",
                ArticleNumber = "ART-0815",
                BuyerArticleNumber = "MAT-4711",
                Gtin = "4012345001235",
                OrderLine = "30",
                Period = new(new(2026, 11, 3), new(2026, 11, 5)),
                Discounts = [Adjustment.Percent(0.125m, "Mengenrabatt"), Adjustment.Fixed(1.11m, "Kulanz")],
                Charges = [Adjustment.Percent(0.05m, "Eilzuschlag"), Adjustment.Fixed(2.22m, "Verpackung")],
            },
            new("Beratung", 1.75m, Unit.Hour, 640m, Reduced),
            new("Schulung", 1, Unit.Other("E48", "Einsatz"), 333m, Vat.Exempt("Steuerfrei nach § 4 Nr. 21 UStG", "VATEX-EU-132-1I")),
        ],
        Discounts = [Adjustment.Percent(0.015m, "Bonus"), Adjustment.Fixed(13.13m, "Gutschein", Reduced)],
        Charges = [Adjustment.Percent(0.0075m, "Mautanteil", Full), Adjustment.Fixed(17.17m, "Versand", Full)],
        Prepaid = 123.45m,
        Payment = new()
        {
            DueDate = new(2027, 2, 11),
            EarlyPayments = [new(new(2027, 1, 13), 0.03m), new(new(2027, 1, 22), 0.0125m)],
            Iban = "DE02 1203 0000 0000 2020 51",
            Bic = "BYLADEM1001",
            AccountName = "Verkäufer Treuhand",
            Reference = "RF18 5390",
        },
    };
}
