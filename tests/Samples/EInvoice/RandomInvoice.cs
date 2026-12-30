using Folikon.EInvoice;

namespace Folikon.Samples;

/// <summary>Invoices that nobody would think of, but that are allowed. The same seed always gives the same one.</summary>
internal static class RandomInvoice
{
    private static readonly string[] Cultures = ["de-DE", "fr-FR", "en-GB", "de-CH", "fr-BE", "en-IE"], Currencies = ["EUR", "EUR", "SEK", "HUF", "JPY"];

    private static readonly string[] Words = ["Schraube", "Größe", "« Café »", "A&B", "<neu>", "\"Pro\"", "Ångström", "Œuvre", "naïve", "4,0 × 40", "Łódź", "Straßenbahnhaltestelle", "Ελλάδα", "–", "50 %", "O’Neill"];

    private static readonly Unit[] Units = [Unit.Piece, Unit.Hour, Unit.Day, Unit.LumpSum, Unit.SquareMetre, Unit.KilowattHour, Unit.Other("CMT", "cm")];

    private static readonly decimal[] Rates = [0.19m, 0.07m, 0.2m, 0.1m, 0.055m, 0.021m, 0.25m, 0.081m];

    public static Invoice Create(int seed)
    {
        var random = new Random(seed);
        bool Chance(double share) => random.NextDouble() < share;
        T Pick<T>(IReadOnlyList<T> from) => from[random.Next(from.Count)];
        string Text(int most) => string.Join(' ', Enumerable.Range(0, random.Next(1, most + 1)).Select(_ => Pick(Words)));
        string? Maybe(double share) => Chance(share) ? Text(6) : null;
        DateOnly Day() => new DateOnly(2026, 1, 1).AddDays(random.Next(700));
        // Many amounts end in exactly half a cent, where rounding matters.
        decimal Number(int most, int decimals) => Chance(0.3) ? random.Next(most * 200) / 200m : Math.Round((decimal)random.NextDouble() * most, random.Next(decimals + 1));

        // Something outside the scope of VAT cannot be together with anything else, and nobody may have a VAT ID.
        var isOutside = Chance(0.08);
        Vat[] kinds = isOutside ? [Vat.OutsideScope("Not covered by VAT")]
            : [.. Enumerable.Range(0, random.Next(1, 5)).Select(_ => random.Next(12) switch
            {
                0 => Vat.Zero, 1 => Vat.ReverseCharge, 2 => Vat.IntraEuSupply, 3 => Vat.Export, 4 => Vat.Exempt("Exempt for a good reason", "VATEX-EU-132"),
                _ => Vat.Standard(Pick(Rates)),
            }).Distinct()];

        // Without lines, they are for a line.
        IReadOnlyList<Adjustment> Adjustments(double share, IReadOnlyList<InvoiceLine>? of = null) => [.. Enumerable.Range(0, Chance(share) ? random.Next(1, 4) : 0).Select(_ => Chance(0.5)
            ? Adjustment.Percent(random.Next(1, 4000) / 10_000m, Text(2), of is null || Chance(0.5) ? null : Pick(of).Vat)
            : Adjustment.Fixed(Number(50, 3), Text(2), of is null ? null : Pick(kinds)))];

        var lines = Enumerable.Range(0, Chance(0.2) ? random.Next(1, 41) : random.Next(1, 6)).Select(_ => new InvoiceLine(Text(5), Chance(0.1) ? -Number(20, 4) : Number(2000, 4), Pick(Units), Number(500, 6), Pick(kinds))
        {
            PriceQuantity = Chance(0.15) ? Pick([10m, 100m, 1000m, 2.5m]) : 1,
            Description = Maybe(0.3),
            Note = Maybe(0.1),
            ArticleNumber = Chance(0.3) ? $"A-{random.Next(100_000)}" : null,
            BuyerArticleNumber = Chance(0.1) ? $"B-{random.Next(100_000)}" : null,
            Gtin = Chance(0.1) ? "4012345001235" : null,
            OrderLine = Chance(0.1) ? $"{random.Next(100)}" : null,
            Period = Chance(0.1) ? new(new(2026, 3, 1), Chance(0.5) ? new(2026, 3, 31) : null) : null,
            Discounts = Adjustments(0.2),
            Charges = Adjustments(0.1),
        }).ToList();

        var isCredit = Chance(0.2);
        var iban = Chance(0.8) ? "DE89 3704 0044 0532 0130 00" : null;
        return new()
        {
            Kind = isCredit ? InvoiceKind.CreditNote : InvoiceKind.Invoice,
            Number = $"R-{seed}/2026",
            Date = Day(),
            Culture = Pick(Cultures),
            Currency = Pick(Currencies),
            Seller = new()
            {
                Name = Text(3), Address = new(Text(2), $"{random.Next(10_000, 99_999)}", Text(1), Pick(["DE", "FR", "CH", "IE"])) { Line2 = Maybe(0.2), Region = Maybe(0.1) },
                VatId = isOutside ? null : "DE123456789", TaxNumber = isOutside || Chance(0.3) ? "12/345/67890" : null, CompanyId = isOutside || Chance(0.3) ? new("HRB 12345") : null,
                LegalInformation = Maybe(0.3), Phone = Chance(0.5) ? "+49 221 555 010" : null, Email = Chance(0.5) ? "a@b.example" : null, ContactName = Maybe(0.2), Number = Chance(0.2) ? "L-1" : null,
            },
            Buyer = new()
            {
                Name = Text(4), Address = new(Text(2), Chance(0.9) ? "1010" : "", Text(1), Pick(["DE", "AT", "FR", "XI"])), VatId = isOutside ? null : "ATU12345678",
                ContactName = Maybe(0.3), Number = Chance(0.5) ? $"K-{random.Next(1000)}" : null, CompanyId = Chance(0.2) ? new("987654321", "0002") : null,
            },
            DeliveryDate = Day(),
            DeliveryPlace = new(new(Text(2), "5020", Text(1), Pick(["AT", "FR"]))) { Name = Maybe(0.5) },
            Period = Chance(0.3) ? new(new(2026, 1, 1), new(2026, 12, 31)) : null,
            Lines = lines,
            Discounts = Adjustments(0.3, lines),
            Charges = Adjustments(0.3, lines),
            Prepaid = Chance(0.2) ? Number(5000, 2) : 0,
            References = new() { Order = Chance(0.5) ? $"PO-{random.Next(10_000)}" : null, Buyer = Maybe(0.2), Contract = Maybe(0.1), Project = Maybe(0.1), DeliveryNote = Maybe(0.1), SalesOrder = Maybe(0.1) },
            PrecedingInvoices = isCredit || Chance(0.1) ? [new("R-1", Chance(0.7) ? Day() : null)] : [],
            Notes = Chance(0.3) ? [new(Text(20)), new(Text(3), "AAK")] : [],
            Payment = isCredit || Chance(0.2)
                ? new() { Terms = Text(8), Iban = iban }
                : new() { DueDate = Day(), Iban = iban, Bic = iban is null ? null : "MUSTDEFFXXX", AccountName = iban is null ? null : Maybe(0.2), EarlyPayments = Chance(0.3) ? [new(Day(), 0.02m)] : [] },
        };
    }

    /// <summary>To a German authority. What every XRechnung needs is there, and everything else is as wild as usual.</summary>
    public static Invoice CreateXRechnung(int seed)
    {
        var random = new Random(~seed);
        var invoice = Create(seed);
        var address = invoice.Buyer.Address;
        SupportingDocument[] documents = [new("Stunden.csv", "Tag;Stunden\n1;8\n"u8.ToArray(), "Größe & Dauer"), new("«Foto» & Plan.PDF", [1, 2, 3])];
        return invoice with
        {
            // Rounded to whole yen, percentages are too far off for the official rules.
            Currency = invoice.Currency == "JPY" ? "EUR" : invoice.Currency,
            Seller = invoice.Seller with { ContactName = invoice.Seller.ContactName ?? "Buchhaltung", Phone = invoice.Seller.Phone ?? "0221 555", Email = invoice.Seller.Email ?? "a@b.example", ElectronicAddress = ElectronicAddress.Email("a@b.example") },
            Buyer = invoice.Buyer with { ElectronicAddress = ElectronicAddress.LeitwegId("991-01484-64"), Address = address.PostalCode.Length > 0 ? address : address with { PostalCode = "1010" } },
            References = invoice.References with { Buyer = invoice.References.Buyer ?? "991-01484-64" },
            Payment = invoice.Payment! with { EarlyPayments = [.. invoice.Payment.EarlyPayments.Select(e => e with { Until = invoice.Date.AddDays(random.Next(31)), Discount = random.Next(1, 1000) / 10_000m })] },
            SupportingDocuments = documents[..random.Next(3)],
        };
    }

    /// <summary>The same invoice, but the seller collects the money by direct debit or from a card, or has already done it.</summary>
    public static Invoice Collected(Invoice invoice, int seed)
    {
        var random = new Random(~seed);
        var (day, gross) = (invoice.Date.AddDays(random.Next(1, 31)), invoice.GetTotals().Gross);
        // A credit note has to say how the buyer gets the money.
        var terms = random.Next(3) == 0 || invoice.Kind == InvoiceKind.CreditNote ? "Wie vereinbart." : null;
        var card = new PaymentCard(random.Next(2) == 0 ? "1234" : "123456") { Holder = random.Next(2) == 0 ? "Zoë Œuvrard" : null };
        return (seed % 3) switch
        {
            0 => invoice with { Payment = new() { DueDate = day, Terms = terms, Reference = random.Next(2) == 0 ? invoice.Number : null, DirectDebit = new($"M-{seed}/{random.Next(100)}", "DE98ZZZ09999999999") { Iban = "DE89 3704 0044 0532 0130 00" } } },
            1 when gross > 0 && invoice.Kind == InvoiceKind.Invoice => invoice with { Prepaid = gross, Payment = new() { Terms = terms, Card = card } },
            _ => invoice with { Payment = new() { DueDate = day, Terms = terms, Card = card } },
        };
    }

    /// <summary>Between French companies: invoices, credit notes, and invoices that are already paid.</summary>
    public static Invoice CreateFrench(int seed)
    {
        var random = new Random(seed);
        var good = EInvoiceSamples.French(random.Next(1, 9));
        var date = new DateOnly(2026, 9, 1).AddDays(random.Next(500));
        var invoice = Create(seed * 31) with
        {
            Number = $"F{seed}-2026/{random.Next(100)}", Date = date, Culture = random.Next(4) == 0 ? "en-GB" : "fr-FR", Currency = "EUR",
            Seller = good.Seller, Buyer = good.Buyer, Lines = good.Lines, Discounts = random.Next(2) == 0 ? good.Discounts : [], Charges = random.Next(2) == 0 ? good.Charges : [],
            PrecedingInvoices = [new("F-1", date.AddDays(-20)), new("F-2")], Prepaid = 0, Kind = InvoiceKind.Invoice,
            Notes = random.Next(2) == 0 ? [new("B2B", "BAR"), new("Frais : 40 €", "PMT")] : [],
            Payment = good.Payment! with { DueDate = date.AddDays(random.Next(60)) },
            France = good.France! with { Sale = (FrenchSale)random.Next(3) },
        };
        return (seed % 3) switch
        {
            0 => invoice,
            1 => invoice with { Kind = InvoiceKind.CreditNote, Payment = new() { Terms = "Nous vous rembourserons." } },
            _ => invoice with { Prepaid = invoice.GetTotals().Gross, France = invoice.France! with { PaidOn = date.AddDays(random.Next(40) - 20) } },
        };
    }
}
