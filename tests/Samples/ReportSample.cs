using Folikon;

namespace Folikon.Samples;

/// <summary>A long report, written with the public API only. The company, its customers and all numbers are made up.</summary>
internal static class ReportSample
{
    private const string Contents = "inhalt";

    private static readonly string[] Months = ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"];

    private static readonly (string Name, string Anchor, int Size, string About, string Plan)[] Regions =
    [
        ("Süd", "sued", 410, "Der Süden bleibt die stärkste Region. Zwei neue Lager in Augsburg und Ulm haben die Lieferzeit auf einen Tag verkürzt, und viele Betriebe bestellen seitdem öfter und in kleineren Mengen.", "Das Lager in Ulm bekommt einen dritten Kommissionierplatz, weil es im Herbst an seine Grenze kam."),
        ("West", "west", 270, "Im Westen wurden im Frühjahr drei große Baustellen verschoben. Das hat den Absatz von Befestigungstechnik gebremst, während der Verkauf an das Handwerk stabil blieb.", "Der Außendienst besucht ab März auch Betriebe mit weniger als fünf Beschäftigten."),
        ("Nord", "nord", 190, "Im Norden wächst vor allem der Bedarf an Arbeitsschutz. Werften und Windparks haben Rahmenverträge geschlossen, die bis 2028 laufen.", "Für die Windparks wird ein eigenes Sortiment mit seewasserfesten Teilen zusammengestellt."),
        ("Ost", "ost", 130, "Der Osten ist die kleinste deutsche Region, holt aber auf. Der neue Abholmarkt in Leipzig hat in seinem ersten Jahr mehr als tausend Betriebe beliefert.", "Ein zweiter Abholmarkt in Dresden wird geprüft."),
        ("Österreich", "oesterreich", 95, "In Österreich hat die Umstellung auf das neue Bestellsystem im Juli zu Verzögerungen geführt. Seit September ist der Rückstand abgebaut.", "Die Preislisten werden künftig zum selben Tag wie in Deutschland umgestellt."),
        ("Schweiz", "schweiz", 60, "Die Schweiz ist klein, aber einträglich: Der durchschnittliche Auftrag ist fast doppelt so groß wie in den anderen Regionen.", "Die Verzollung übernimmt ab April ein Dienstleister, damit Sendungen nicht mehr an der Grenze warten."),
    ];

    private static readonly (string Name, string About, string[] Articles)[] Groups =
    [
        ("Elektrowerkzeuge", "Akkugeräte haben die Geräte mit Kabel fast vollständig abgelöst. Gefragt sind Serien, bei denen ein Akku in alle Maschinen passt.", ["Akkuschrauber 18 V", "Bohrhammer SDS-plus", "Winkelschleifer 125 mm", "Tauchsäge mit Schiene", "Oberfräse 1.400 W"]),
        ("Handwerkzeuge", "Der Absatz ist seit Jahren gleichmäßig. Betriebe ersetzen, was verloren geht, und achten dabei mehr auf Haltbarkeit als auf den Preis.", ["Schraubendrehersatz, 12-teilig", "Schonhammer 40 mm", "Zangensatz isoliert", "Stechbeitel 20 mm", "Bügelsäge 300 mm"]),
        ("Befestigung", "Schrauben und Dübel sind das größte Sortiment nach Stückzahl. Die Preise folgen dem Stahl, der im Sommer deutlich billiger wurde.", ["Holzschrauben 4,0 × 40 mm", "Rahmendübel 10 × 100 mm", "Bolzenanker M12", "Gewindestange M10", "Montageschaum 750 ml"]),
        ("Arbeitsschutz", "Neue Vorschriften für Gehörschutz und Atemschutz haben viele Betriebe veranlasst, ihre Ausstattung zu erneuern.", ["Sicherheitsschuhe S3", "Gehörschutz mit Funk", "Schutzbrille klar", "Handschuhe Größe 10", "Atemschutzmaske FFP3"]),
        ("Sägen und Schneiden", "Sägeblätter werden häufiger nachgeschärft als neu gekauft. Der Schärfdienst wächst deshalb schneller als der Verkauf.", ["Kreissägeblatt 190 mm", "Trennscheiben 125 mm", "Stichsägeblätter Holz", "Diamantscheibe 230 mm", "Schärfdienst je Blatt"]),
        ("Messen und Prüfen", "Lasergeräte sind so günstig geworden, dass sie auch kleine Betriebe kaufen. Das klassische Sortiment geht langsam zurück.", ["Kreuzlinienlaser grün", "Entfernungsmesser 50 m", "Wasserwaage 80 cm", "Gliedermaßstab 2 m", "Feuchtemesser"]),
        ("Werkstatteinrichtung", "Große Aufträge für komplette Werkstätten schwanken stark. In diesem Jahr kamen sie vor allem von Berufsschulen.", ["Werkbank 2 m, Buche", "Schubladenschrank", "Regal für schwere Lasten", "Lochwand mit Haken", "Arbeitsleuchte LED"]),
        ("Zubehör und Verschleißteile", "Bohrer, Bits und Schleifmittel werden zu jeder Bestellung dazugelegt. Sie bringen wenig Umsatz, aber viele Kunden zurück.", ["Bohrersatz HSS-Co", "Bit-Satz Torx", "Schleifpapier Körnung 120", "Akku 5,0 Ah", "Staubbeutel, 10 Stück"]),
    ];

    private static readonly string[] Trades = ["Tischlerei", "Zimmerei", "Metallbau", "Dachdeckerei", "Elektrotechnik", "Schreinerei", "Trockenbau", "Fensterbau", "Bauservice", "Messebau"];
    private static readonly string[] Names = ["Ackermann", "Böhm", "Çelik", "Dietrich", "Ebert", "Fröhlich", "Groß", "Hübner", "Iwanow", "Jäger", "Köhler", "Löffler", "Müller & Söhne", "Nováková", "Österle", "Preuß", "Quandt", "Rößler"];

    private sealed record Customer(string Name, int Region, decimal Before, decimal Now);

    /// <summary>Sales in thousands of euros by region, group, year and month. A simple formula, so that they are the same everywhere.</summary>
    private static decimal Sales(int region, int group, int year, int month)
    {
        int[] seasons = [82, 85, 101, 106, 109, 104, 91, 84, 108, 117, 114, 99], shares = [24, 11, 18, 13, 9, 7, 10, 8];
        var change = year == 2025 ? 100 : 98 + (region * 7 + group * 5 + 3) % 13;
        var noise = 94 + (region * 31 + group * 17 + month * 23 + (year - 2025) * 11) % 13;
        return Math.Round(Regions[region].Size * (decimal)seasons[month] * shares[group] * change * noise / 100_000_000m, 1);
    }

    private static decimal Sum(int year, int? region = null, int? group = null, int? month = null) =>
        Enumerable.Range(0, Regions.Length).Where(r => region is null || r == region).Sum(r =>
            Enumerable.Range(0, Groups.Length).Where(g => group is null || g == group).Sum(g =>
                Enumerable.Range(0, 12).Where(m => month is null || m == month).Sum(m => Sales(r, g, year, m))));

    private static List<Customer> Customers() => [.. Enumerable.Range(0, 320).Select(i =>
    {
        var region = i * 11 % Regions.Length;
        // Regions with more sales have larger customers.
        var before = Math.Round(8m * Regions[region].Size / (i + 9) * (90 + i * 37 % 21) / 100, 1);
        return new Customer($"{Trades[i * 7 % Trades.Length]} {Names[i * 5 % Names.Length]}{(i >= 180 ? " GmbH" : i >= 90 ? " KG" : "")}", region, before, Math.Round(before * (92 + i * 13 % 27) / 100, 1));
    })];

    public static PdfDocument Create() => Pdf.Create(doc =>
    {
        doc.Title("Umsatzbericht 2026").Culture("de-DE").Author("Muster Werkzeug GmbH").Created(new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero));
        doc.Header(h => h.Row(r =>
        {
            r.Item(c => c.Paragraph("Umsatzbericht 2026"));
            r.Item(c => c.Paragraph("Muster Werkzeug GmbH").AlignRight());
        }));
        doc.Footer(f => f.PageNumbers("Seite {0} von {1}").AlignRight());

        doc.Section(Cover);
        doc.Heading("Inhalt").Anchor(Contents);
        doc.TableOfContents();

        var customers = Customers();
        Summary(doc);
        ByRegion(doc, customers);
        ByGroup(doc);
        ByCustomer(doc, customers);
        Delivery(doc);
        doc.Section(MonthlyAppendix);
        doc.Section(QuarterlyAppendix);
        Terms(doc);
    });

    private static void Cover(SectionBuilder page)
    {
        page.Margins(top: 38.Mm, right: 22.Mm, bottom: 14.Mm, left: 22.Mm).Header(_ => { }).Footer(_ => { });
        page.Background(ImageSource.FromFile(Path.Combine(AppContext.BaseDirectory, "svg", "cover.svg")));
        page.Paragraph("Umsatzbericht").Size(38).Bold().Color(Color.FromHex("#1F4E79")).SpaceAfter(0);
        page.Paragraph("2026").Size(38).Color(Color.FromHex("#D9772B")).SpaceAfter(6);
        page.Paragraph("Regionen, Produktgruppen und Kunden").Size(14).Color(Color.FromHex("#667085"));
    }

    private static void Summary(DocumentBuilder doc)
    {
        var (before, now) = (Sum(2025), Sum(2026));
        Chapter(doc, "Zusammenfassung", "zusammenfassung");
        doc.Paragraph($"Der Umsatz ist im Jahr 2026 auf {Money(doc, now)} gestiegen. Das sind {Percent(doc, now / before - 1)} mehr als im Jahr davor. Fast alle Regionen und Produktgruppen haben dazu beigetragen.");
        doc.Row(r =>
        {
            r.Gap(10);
            foreach (var (label, value) in new[] { ("Umsatz 2026", Money(doc, now)), ("Umsatz 2025", Money(doc, before)), ("Veränderung", Percent(doc, now / before - 1)) })
            {
                r.Item(c => c.Box(b =>
                {
                    b.Paragraph(label).Size(8).Color(Color.FromHex("#667085")).SpaceAfter(0);
                    b.Paragraph(value).Size(15).Bold().Color(Color.FromHex("#1F4E79"));
                }).Background(Color.FromHex("#F2F6FA")).Padding(10));
            }
        });
        doc.Paragraph("Das Wichtigste in Kürze:").KeepWithNext();
        doc.List(l =>
        {
            l.Item(i => i.Paragraph(p => p.Text("Die Region ").Text("Süd").LinkTo("sued").Text(" bringt mehr als ein Drittel des Umsatzes.")));
            l.Item(i =>
            {
                i.Paragraph("Drei Produktgruppen machen mehr als die Hälfte aus:");
                i.NumberedList(n => { foreach (var g in Enumerable.Range(0, Groups.Length).OrderByDescending(g => Sum(2026, group: g)).Take(3)) n.Item(i => i.Paragraph(Groups[g].Name).LinkTo($"gruppe-{g}")); });
            });
            l.Item(i => i.Paragraph(p => p.Text("Die Lieferzeit ist auf 1,4 Tage gesunken. Wie sie gemessen wird, steht im Kapitel ").Text("Lager und Lieferung").LinkTo("lieferung").Text(".")));
            l.Item("Kein Kunde hat einen Anteil von mehr als 3 %. Der Umsatz hängt also nicht von wenigen Betrieben ab.");
        });
        doc.Image(ReportCharts.Months("monate", MonthsOf(2025), MonthsOf(2026), Months, doc.Format), $"Umsatz je Monat in Tausend Euro, 2026 und 2025. Beide Jahre haben ihren Höhepunkt im Oktober. Dezember 2026: {doc.Format.Number(Sum(2026, month: 11), 0)}.");
        Caption(doc, "Umsatz je Monat in Tausend Euro");
        doc.Paragraph(p => p.Text("Alle Beträge sind netto, also ohne Umsatzsteuer. Zahlen zur Branche veröffentlicht der ").Text("Fachverband").Link("https://www.example.org/branche", "Website des Fachverbands")
            .Text(". Fragen beantwortet das Controlling unter ").Text("controlling@muster.example").Link("mailto:controlling@muster.example").Text("."));
        Back(doc);
    }

    private static void ByRegion(DocumentBuilder doc, List<Customer> customers)
    {
        Chapter(doc, "Umsatz nach Region", "regionen");
        doc.Paragraph("Die Regionen richten sich nach dem Ort, an den geliefert wird, und nicht nach dem Sitz des Kunden. Wer in mehreren Regionen baut, erscheint deshalb in jeder davon.");
        doc.Image(ReportCharts.Bars("regionen", [.. Regions.Select((r, i) => (r.Name, Sum(2026, i)))], doc.Format), $"Umsatz 2026 je Region in Tausend Euro. Süd führt mit {doc.Format.Number(Sum(2026, 0), 0)}.");
        Caption(doc, "Umsatz 2026 je Region in Tausend Euro");
        Comparison(doc, "Region", [.. Regions.Select((r, i) => (r.Name, Sum(2025, i), Sum(2026, i)))]);

        foreach (var (i, region) in Regions.Index())
        {
            var (before, now) = (MonthsOf(2025, i), MonthsOf(2026, i));
            var (best, worst) = (now.IndexOf(now.Max()), now.IndexOf(now.Min()));
            doc.PageBreak();
            doc.Heading(region.Name, 2).Anchor(region.Anchor);
            doc.Paragraph(region.About);
            doc.Paragraph($"Zusammen sind es {Money(doc, now.Sum())} nach {Money(doc, before.Sum())} im Vorjahr. Der stärkste Monat war {Months[best]} mit {Money(doc, now[best])}, der schwächste {Months[worst]} mit {Money(doc, now[worst])}.");
            doc.Paragraph(p => p.Text("Ausblick: ").Bold().Text(region.Plan));
            if (i % 3 == 0)
            {
                doc.Image(ReportCharts.Months($"monate-{region.Anchor}", before, now, Months, doc.Format), $"Umsatz der Region {region.Name} je Monat in Tausend Euro, 2026 und 2025.");
                Caption(doc, $"Umsatz der Region {region.Name} je Monat in Tausend Euro");
            }
            doc.Heading("Monate", 3);
            Comparison(doc, "Monat", [.. Months.Select((m, j) => (m, before[j], now[j]))]);
            doc.Heading("Produktgruppen", 3);
            Comparison(doc, "Gruppe", [.. Groups.Select((g, j) => (g.Name, Sum(2025, i, j), Sum(2026, i, j)))]);
            doc.Heading("Größte Kunden", 3);
            Comparison(doc, "Kunde", [.. customers.Where(c => c.Region == i).OrderByDescending(c => c.Now).Take(15).Select(c => (c.Name, c.Before, c.Now))], hasTotal: false);
        }
        Back(doc);
    }

    private static void ByGroup(DocumentBuilder doc)
    {
        Chapter(doc, "Umsatz nach Produktgruppe", "gruppen");
        doc.Paragraph("Jeder Artikel gehört zu genau einer Gruppe. Sätze aus mehreren Artikeln zählen zu der Gruppe, die den größten Teil des Preises ausmacht.");
        doc.Image(ReportCharts.Bars("gruppen", [.. Groups.Select((g, i) => (g.Name.Replace(" und Verschleißteile", ""), Sum(2026, group: i))).OrderByDescending(g => g.Item2)], doc.Format), "Umsatz 2026 je Produktgruppe in Tausend Euro, die größte zuerst: Elektrowerkzeuge.");
        Caption(doc, "Umsatz 2026 je Produktgruppe in Tausend Euro");
        Comparison(doc, "Gruppe", [.. Groups.Select((g, i) => (g.Name, Sum(2025, group: i), Sum(2026, group: i)))]);

        foreach (var (i, group) in Groups.Index())
        {
            doc.PageBreak();
            doc.Heading(group.Name, 2).Anchor($"gruppe-{i}");
            doc.Paragraph(group.About);
            if (i % 4 == 0)
            {
                doc.Image(ReportCharts.Months($"gruppe-{i}", MonthsOf(2025, group: i), MonthsOf(2026, group: i), Months, doc.Format), $"Umsatz der Gruppe {group.Name} je Monat in Tausend Euro, 2026 und 2025.");
                Caption(doc, $"Umsatz der Gruppe {group.Name} je Monat in Tausend Euro");
            }
            doc.Heading("Regionen", 3);
            Comparison(doc, "Region", [.. Regions.Select((r, j) => (r.Name, Sum(2025, j, i), Sum(2026, j, i)))]);
            doc.Heading("Meistverkaufte Artikel", 3);
            doc.NumberedList(l =>
            {
                foreach (var (j, article) in group.Articles.Index())
                    l.Item($"{article}: {Money(doc, Math.Round(Sum(2026, group: i) * (22 - 3 * j) / 100, 1))}, das sind {doc.Format.Percent((22 - 3 * j) / 100m)} der Gruppe");
            });
            doc.Heading("Monate", 3);
            Comparison(doc, "Monat", [.. Months.Select((m, j) => (m, Sum(2025, group: i, month: j), Sum(2026, group: i, month: j)))]);
        }
        Back(doc);
    }

    private static void ByCustomer(DocumentBuilder doc, List<Customer> customers)
    {
        Chapter(doc, "Kunden", "kunden");
        doc.Paragraph($"Die Tabelle zeigt die {customers.Count} größten Kunden. Zusammen haben sie {Money(doc, customers.Sum(c => c.Now))} umgesetzt. Kleinere Kunden sind nur in den Summen der Regionen enthalten.");
        doc.Table(customers.OrderByDescending(c => c.Now).Index(), t =>
        {
            t.Column("Nr.", c => c.Index + 1);
            t.Column("Kunde", c => c.Item.Name);
            t.Column("Region", c => Regions[c.Item.Region].Name);
            t.Column("2025 in T€", c => c.Item.Before).AsNumber(decimals: 1);
            t.Column("2026 in T€", c => c.Item.Now).AsNumber(decimals: 1);
            t.Column("Veränderung", c => c.Item.Now / c.Item.Before - 1).AsPercent(decimals: 1);
        });
        Back(doc);
    }

    private static void Delivery(DocumentBuilder doc)
    {
        Chapter(doc, "Lager und Lieferung", "lieferung");
        doc.Paragraph("Die Lieferzeit beginnt mit dem Eingang der Bestellung und endet, wenn der Kunde den Empfang bestätigt. Wochenenden und Feiertage zählen nicht mit.");
        doc.Heading("Ablauf einer Bestellung", 2);
        doc.NumberedList(l =>
        {
            l.Item("Die Bestellung kommt über den Webshop, per E-Mail oder als elektronischer Auftrag an.");
            l.Item(i => { i.Paragraph("Das System prüft den Bestand:"); i.List(m => { m.Item("Ist alles da, geht der Auftrag sofort an das nächste Lager."); m.Item("Fehlt etwas, bekommt der Kunde eine Teillieferung, wenn er das möchte."); }); });
            l.Item("Das Lager packt die Ware und übergibt sie bis 17 Uhr dem Spediteur.");
            l.Item("Der Kunde bestätigt den Empfang auf dem Gerät des Fahrers.");
        });
        doc.Heading("Lager", 2);
        doc.Table(t =>
        {
            t.Columns(ColumnSize.Share(2), ColumnSize.Share(3), ColumnSize.Fit, ColumnSize.Fit);
            t.HeaderRow(r => { r.Cell("Standort"); r.Cell("Beliefert"); r.Cell("Fläche").AlignRight(); r.Cell("Lieferzeit").AlignRight(); });
            foreach (var (place, area, size, days) in new[] { ("Köln", "West, Nord", 9400, 1.3m), ("Augsburg", "Süd, Österreich, Schweiz", 7200, 1.5m), ("Ulm", "Süd", 3100, 1.0m), ("Hannover", "Nord, Ost", 6800, 1.6m), ("Leipzig", "Ost", 2500, 1.2m) })
                t.Row(r => { r.Cell(place).RowHeader(); r.Cell(area); r.Cell($"{doc.Format.Number(size)} m²").AlignRight().NoWrap(); r.Cell($"{doc.Format.Number(days, 1)} Tage").AlignRight().NoWrap(); });
        });
        doc.Paragraph(p => p.Text("Die Zahlen aller Monate stehen im ").Text("Anhang A").LinkTo("anhang-a").Text(", die der Quartale im ").Text("Anhang B").LinkTo("anhang-b").Text("."));
        Back(doc);
    }

    private static void MonthlyAppendix(SectionBuilder page)
    {
        page.Page(PageSize.A4.Landscape()).Margins(15.Mm);
        page.Heading("Anhang A: Umsatz je Monat").Anchor("anhang-a");
        page.Paragraph("Umsatz 2026 in Tausend Euro, für jede Region und jede Produktgruppe.");
        var rows = Regions.SelectMany((r, i) => Groups.Select((g, j) => (Region: r.Name, Group: g.Name, Values: Enumerable.Range(0, 12).Select(m => Sales(i, j, 2026, m)).ToArray()))).ToList();
        page.Table(rows, t =>
        {
            t.Column("Region", x => x.Region);
            t.Column("Gruppe", x => x.Group);
            for (var month = 0; month < 12; month++) { var m = month; t.Column(Months[m][..3], x => x.Values[m]).AsNumber(decimals: 1); }
            t.Column("Summe", x => x.Values.Sum()).AsNumber(decimals: 1);
        });
    }

    private static void QuarterlyAppendix(SectionBuilder page)
    {
        page.Page(PageSize.A4.Landscape()).Margins(15.Mm);
        page.Heading("Anhang B: Umsatz je Quartal").Anchor("anhang-b");
        page.Paragraph("Umsatz in Tausend Euro in beiden Jahren.");
        page.Table(t =>
        {
            t.HeaderRow(r => { r.Cell("Region").Span(rows: 2); r.Cell("2025").Span(columns: 4).AlignCenter(); r.Cell("2026").Span(columns: 4).AlignCenter(); });
            t.HeaderRow(r => { foreach (var _ in new[] { 2025, 2026 }) for (var q = 1; q <= 4; q++) r.Cell($"Q{q}").AlignRight(); });
            foreach (var (i, region) in Regions.Index())
                t.Row(r => { r.Cell(region.Name).RowHeader(); foreach (var year in new[] { 2025, 2026 }) for (var q = 0; q < 4; q++) r.Cell(page.Format.Number(Enumerable.Range(3 * q, 3).Sum(m => Sum(year, i, month: m)), 1)).AlignRight(); });
        });
    }

    private static void Terms(DocumentBuilder doc)
    {
        Chapter(doc, "Anhang C: Begriffe", "begriffe");
        foreach (var (term, meaning) in new[]
        {
            ("Auftrag", "Eine Bestellung eines Kunden, auch wenn sie in mehreren Teilen geliefert wird."), ("Lieferzeit", "Arbeitstage zwischen dem Eingang der Bestellung und dem bestätigten Empfang."),
            ("Netto", "Ohne Umsatzsteuer und nach Abzug aller Rabatte."), ("Quartal", "Drei Monate, beginnend mit Januar, April, Juli und Oktober."), ("Umsatz", "Der Nettobetrag aller Rechnungen, abzüglich der Gutschriften."), ("Veränderung", "Der Unterschied zum gleichen Zeitraum des Vorjahres in Prozent."),
        }) doc.Paragraph(p => p.Text(term).Bold().Text($" – {meaning}"));
        Back(doc);
    }

    private static void Chapter(DocumentBuilder doc, string title, string anchor)
    {
        doc.PageBreak();
        doc.Heading(title).Anchor(anchor);
    }

    private static void Caption(DocumentBuilder doc, string text) => doc.Paragraph(text).Size(8.5).Color(Color.FromHex("#667085")).SpaceAfter(14);

    private static void Back(DocumentBuilder doc) => doc.Paragraph("Zurück zum Inhalt").Size(8.5).LinkTo(Contents);

    private static void Comparison(DocumentBuilder doc, string what, List<(string Name, decimal Before, decimal Now)> rows, bool hasTotal = true) => doc.Table(rows, t =>
    {
        t.Column(what, x => x.Name);
        t.Column("2025 in T€", x => x.Before).AsNumber(decimals: 1);
        t.Column("2026 in T€", x => x.Now).AsNumber(decimals: 1);
        t.Column("Veränderung", x => x.Now / x.Before - 1).AsPercent(decimals: 1);
        if (hasTotal) t.Total("Summe", rows.Sum(r => r.Before), rows.Sum(r => r.Now), rows.Sum(r => r.Now) / rows.Sum(r => r.Before) - 1);
    });

    private static List<decimal> MonthsOf(int year, int? region = null, int? group = null) => [.. Enumerable.Range(0, 12).Select(m => Sum(year, region, group, m))];

    private static string Money(DocumentBuilder doc, decimal thousands) => doc.Format.Money(thousands * 1000, "EUR", 0);

    private static string Percent(DocumentBuilder doc, decimal value) => doc.Format.Percent(value, 1);
}
