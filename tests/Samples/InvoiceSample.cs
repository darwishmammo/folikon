using Folikon;

namespace Folikon.Samples;

/// <summary>Complete invoices, written with the public API only. The companies and numbers are made up.</summary>
internal static class InvoiceSample
{
    public sealed record Line(int Position, string Text, decimal Quantity, string Unit, decimal Price, decimal TaxRate)
    {
        public decimal Total => Math.Round(Quantity * Price, 2, MidpointRounding.AwayFromZero);
    }

    public sealed record Tax(decimal Rate, decimal Net)
    {
        public decimal Amount => Math.Round(Net * Rate, 2, MidpointRounding.AwayFromZero);
    }

    private sealed record Words(string Culture, string Title, string From, string[] To, string[] InfoLabels, string Intro, string Position, string Text, string Quantity, string Unit, string Price,
        string Rate, string Total, string Net, Func<string, string, string> Tax, string Sum, Func<string, string> Pay, string Bank, string[] Footer, string Pages, string? Logo);

    private static readonly Color Panel = Color.FromHex("#F2F4F7");

    public static PdfDocument German(int lines) => Create(new("de-DE", "Rechnung 2026-117", "Muster Werkzeug GmbH · Industriestraße 12 · 50667 Köln",
        ["Schreinerei Groß & Söhne", "Frau Jäger", "Lindenallee 8", "10115 Berlin"], ["Rechnungsnummer", "Rechnungsdatum", "Lieferdatum", "Kundennummer"],
        "Sehr geehrte Frau Jäger,\nvielen Dank für Ihren Auftrag. Wir berechnen Ihnen die folgenden Lieferungen und Leistungen:",
        "Pos.", "Bezeichnung", "Menge", "Einheit", "Einzelpreis", "USt.", "Betrag", "Nettobetrag", (rate, net) => $"Umsatzsteuer {rate} auf {net}", "Rechnungsbetrag",
        date => $"Bitte überweisen Sie den Rechnungsbetrag bis zum {date} auf das unten genannte Konto. Geben Sie dabei die Rechnungsnummer an.",
        "IBAN DE89 3704 0044 0532 0130 00 · BIC COBADEFFXXX · Commerzbank Köln",
        ["Muster Werkzeug GmbH\nIndustriestraße 12\n50667 Köln", "Geschäftsführung: Anna Muster\nAmtsgericht Köln, HRB 12345\nUSt-IdNr. DE123456789", "rechnung@muster.example\n+49 221 555 010"],
        "Seite {0} von {1}", "Logo der Muster Werkzeug GmbH"),
        lines, [("Holzschrauben 4,0 × 40 mm, verzinkt", "Pack", 12.90m, 0.19m), ("Schleifpapier, Körnung 120, für Handschleifer und Deltaschleifer", "Stück", 0.85m, 0.19m),
            ("Fachbuch „Moderne Tischverbindungen“, gebunden", "Stück", 34.90m, 0.07m), ("Leimholzplatte Buche, geölt, 200 × 60 cm. Zuschnitt nach Ihrer Zeichnung vom 3. Dezember, Kanten gerundet", "Stück", 89.50m, 0.19m),
            ("Lieferung und Montage", "Std.", 58.00m, 0.19m), ("Türbänder, Edelstahl, rechts", "Paar", 17.45m, 0.19m)]);

    public static PdfDocument French(int lines) => Create(new("fr-FR", "Facture 2026-0342", "Atelier Dupré SARL · 14, rue de l’Église · 69002 Lyon",
        ["Café des Écoles", "Mme Lefèvre", "3, place d’Armes", "31000 Toulouse"], ["Numéro de facture", "Date de facture", "Date de livraison", "Numéro de client"],
        "Madame,\nnous vous remercions de votre commande et vous prions de trouver ci-dessous le détail des articles livrés :",
        "Pos.", "Désignation", "Quantité", "Unité", "Prix unitaire", "TVA", "Montant HT", "Total HT", (rate, net) => $"TVA {rate} sur {net}", "Total TTC",
        date => $"À régler au plus tard le {date}. En cas de retard de paiement, une indemnité forfaitaire de 40\u00A0€ est due.",
        "IBAN FR76 3000 6000 0112 3456 7890 189 · BIC AGRIFRPP",
        ["Atelier Dupré SARL\n14, rue de l’Église\n69002 Lyon", "SIRET 123 456 789 00012\nRCS Lyon 123 456 789\nTVA FR32123456789", "facturation@dupre.example\n+33 4 55 55 01 01"],
        "Page {0} sur {1}", Logo: null),
        lines, [("Café moulu « Pur arabica », 1 kg", "sachet", 18.40m, 0.055m), ("Tasses à expresso, porcelaine blanche", "lot", 42.00m, 0.20m), ("Entretien de la machine à café, déplacement compris", "forfait", 95.00m, 0.20m),
            ("Sirop de violette", "bouteille", 7.35m, 0.055m), ("Repas servis lors de la formation", "repas", 16.50m, 0.10m)]);

    public static IReadOnlyList<Line> LinesFor(int count, IReadOnlyList<(string Text, string Unit, decimal Price, decimal TaxRate)> products) =>
        [.. Enumerable.Range(0, count).Select(i => (i, p: products[i % products.Count])).Select(x =>
            new Line(x.i + 1, x.p.Text, x.i % 7 == 4 ? 2.5m : 1 + x.i * 5 % 24, x.p.Unit, x.p.Price, x.p.TaxRate))];

    private static PdfDocument Create(Words words, int count, IReadOnlyList<(string, string, decimal, decimal)> products)
    {
        var lines = LinesFor(count, products);
        var taxes = lines.GroupBy(l => l.TaxRate).OrderByDescending(g => g.Key).Select(g => new Tax(g.Key, g.Sum(l => l.Total))).ToList();
        var net = lines.Sum(l => l.Total);
        var date = new DateOnly(2026, 12, 28);

        return Pdf.Create(doc =>
        {
            doc.Title(words.Title).Culture(words.Culture).Author(words.Footer[0].Split('\n')[0]).Created(new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero));
            doc.Margins(top: 15.Mm, right: 20.Mm, bottom: 12.Mm, left: 20.Mm);
            doc.Footer(f => Footer(f, words));

            doc.Row(row =>
            {
                row.Item(left =>
                {
                    left.Paragraph(words.From).Size(7).Color(Color.FromHex("#667085")).SpaceAfter(4);
                    left.Paragraph(string.Join("\n", words.To)).Size(11);
                });
                row.Item(60.Mm, right =>
                {
                    if (words.Logo is not null) right.Image(Path.Combine(AppContext.BaseDirectory, "sample-logo.png"), alt: words.Logo).Width(52.Mm).AlignRight();
                    right.Box(box => Info(box, words, doc.Format, date)).Background(Panel).Padding(8);
                });
                row.Gap(15.Mm);
            });

            doc.Heading(words.Title);
            doc.Paragraph(words.Intro);
            doc.Table(lines, t =>
            {
                t.Column(words.Position, x => x.Position).AsNumber();
                t.Column(words.Text, x => x.Text);
                t.Column(words.Quantity, x => x.Quantity).AsNumber(decimals: 1);
                t.Column(words.Unit, x => x.Unit);
                t.Column(words.Price, x => x.Price).AsMoney("EUR");
                t.Column(words.Rate, x => x.TaxRate).AsPercent(decimals: taxes.Any(x => x.Rate * 100 % 1 != 0) ? 1 : 0);
                t.Column(words.Total, x => x.Total).AsMoney("EUR");
                t.Subtotal(words.Net, net);
                foreach (var tax in taxes)
                    t.Subtotal(words.Tax(doc.Format.Percent(tax.Rate, tax.Rate * 100 % 1 == 0 ? 0 : 1), doc.Format.Money(tax.Net, "EUR")), tax.Amount);
                t.Total(words.Sum, net + taxes.Sum(x => x.Amount));
            });

            doc.KeepTogether(k =>
            {
                k.Paragraph(words.Pay(doc.Format.LongDate(date.AddDays(30))));
                k.Paragraph(words.Bank).Bold();
            });
        });
    }

    private static void Info(ContainerBuilder c, Words words, Formats format, DateOnly date)
    {
        string[] values = [words.Title.Split(' ')[^1], format.Date(date), format.Date(date.AddDays(-7)), "K-10482"];
        c.Row(row =>
        {
            row.Item(i => i.Paragraph(string.Join("\n", words.InfoLabels)).Size(9).SpaceAfter(0));
            row.Fit(i => i.Paragraph(string.Join("\n", values)).Size(9).AlignRight().SpaceAfter(0));
        });
    }

    private static void Footer(ContainerBuilder c, Words words)
    {
        c.Line();
        c.Row(row =>
        {
            foreach (var column in words.Footer) row.Item(i => i.Paragraph(column).Size(7.5).SpaceAfter(0));
            row.Fit(i => i.PageNumbers(words.Pages).Size(7.5).AlignRight()).AlignBottom();
        });
    }
}
