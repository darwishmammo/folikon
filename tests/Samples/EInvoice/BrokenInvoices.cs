using Folikon.EInvoice;

namespace Folikon.Samples;

/// <summary>One mistake in an invoice that is right otherwise.</summary>
/// <param name="Code">The rule it breaks.</param>
/// <param name="Hint">A part of the message: the property that has to change.</param>
/// <param name="Invoice">The invoice.</param>
/// <param name="Name">Tells apart several mistakes against the same rule.</param>
/// <param name="Official">The rule that the official files report, if it is another one. Null means that they do not notice the mistake.</param>
internal sealed record BrokenInvoice(string Code, string Hint, Invoice Invoice, string Name, string? Official)
{
    /// <summary>For a mistake that already breaks the schema, so that no rules are applied.</summary>
    public const string Schema = "schema";
}

/// <summary>Every mistake that Folikon looks for.</summary>
internal static class BrokenInvoices
{
    private static readonly Vat Full = Vat.Standard(0.19m), Reduced = Vat.Standard(0.07m);

    public static IReadOnlyList<BrokenInvoice> All { get; } = Create();

    /// <summary>Mistakes against the rules for invoices between French companies.</summary>
    public static IReadOnlyList<BrokenInvoice> French { get; } = CreateFrench();

    /// <summary>Mistakes in an XRechnung. As a ZUGFeRD invoice, each of them is right.</summary>
    public static IReadOnlyList<BrokenInvoice> XRechnung { get; } = CreateXRechnung();

    private static List<BrokenInvoice> CreateXRechnung()
    {
        var good = EInvoiceSamples.Authority();
        var (seller, buyer, line, payment) = (good.Seller, good.Buyer, good.Lines[0], good.Payment!);
        var place = new Address("Bauhof 1", "12345", "Beispielhausen", "DE");
        var list = new List<BrokenInvoice>();

        void Add(string code, string hint, Invoice invoice, string name = "", string? official = "same") => list.Add(new(code, hint, invoice, name, official == "same" ? code : official));
        Invoice Line(InvoiceLine changed) => good with { Lines = [changed] };

        Add("BR-DE-5", "Seller.ContactName", good with { Seller = seller with { ContactName = null } });
        Add("BR-DE-6", "Seller.Phone", good with { Seller = seller with { Phone = null } });
        Add("BR-DE-7", "Seller.Email", good with { Seller = seller with { Email = null } });
        Add("BR-DE-3", "Seller.Address.City", good with { Seller = seller with { Address = seller.Address with { City = "" } } });
        Add("BR-DE-4", "Seller.Address.PostalCode", good with { Seller = seller with { Address = seller.Address with { PostalCode = " " } } });
        Add("BR-DE-8", "Buyer.Address.City", good with { Buyer = buyer with { Address = buyer.Address with { City = "" } } });
        Add("BR-DE-9", "Buyer.Address.PostalCode", good with { Buyer = buyer with { Address = buyer.Address with { PostalCode = "" } } });
        Add("BR-DE-10", "DeliveryPlace.Address.City", good with { DeliveryPlace = new(place with { City = "" }) });
        Add("BR-DE-11", "DeliveryPlace.Address.PostalCode", good with { DeliveryPlace = new(place with { PostalCode = "" }) });
        Add("BR-DE-15", "References.Buyer", good with { References = new() });
        Add("PEPPOL-EN16931-R020", "Seller.ElectronicAddress", good with { Seller = seller with { ElectronicAddress = null } });
        Add("PEPPOL-EN16931-R010", "Buyer.ElectronicAddress", good with { Buyer = buyer with { ElectronicAddress = null } });
        Add("BR-DE-18", "Payment.Terms", good with { Payment = new() { Terms = "#12 beachten", Iban = payment.Iban } }, "other line");
        Add("BR-DE-18", "Payment.Terms", good with { Payment = new() { Terms = "Sofort.\n#SKONTO#TAGE=7#PROZENT=3#", Iban = payment.Iban } }, "without decimals");
        // The specification forbids the sign in all other texts, but the validator does not look for it there.
        Add("BR-DE-18", "Payment.Terms", good with { Payment = new() { Terms = "Zu Bestellung #12", Iban = payment.Iban } }, "inside a line", official: null);
        Add("BR-DE-18", "Payment.EarlyPayments[0]", good with { Payment = payment with { EarlyPayments = [new(good.Date.AddDays(-1), 0.02m)] } }, "past");
        // Rounding would make it another discount, which nobody would notice.
        Add("BR-DE-18", "Payment.EarlyPayments[0]", good with { Payment = payment with { EarlyPayments = [new(good.Date.AddDays(7), 0.01255m)] } }, "decimals", official: null);
        var december = new Period(new(2026, 12, 1), new(2026, 12, 31));
        Add("PEPPOL-EN16931-R110", "Lines[0].Period", Line(line with { Period = new(new(2026, 11, 30), new(2026, 12, 4)) }) with { Period = december });
        Add("PEPPOL-EN16931-R111", "Lines[0].Period", Line(line with { Period = new(new(2026, 12, 4), new(2027, 1, 1)) }) with { Period = december });
        Add("PEPPOL-EN16931-R040", "Lines[0].Discounts[0]", Line(line with { Quantity = 1, UnitPrice = 333, Discounts = [Adjustment.Percent(0.1m, "Rabatt")] }) with { Currency = "JPY" }, "line");
        Add("PEPPOL-EN16931-R040", "Charges[0]", Line(line with { Quantity = 1, UnitPrice = 333 }) with { Currency = "JPY", Charges = [Adjustment.Percent(0.1m, "Versand")] }, "invoice");
        Add("BR-DE-31", "Payment.DirectDebit.Iban", good with { Payment = new() { DueDate = payment.DueDate, DirectDebit = new("M-1", "DE98ZZZ09999999999") } });
        Add("FOL124", "France", good with { France = new() { Sale = FrenchSale.Goods, LatePaymentPenalties = "Pénalités de retard : 10 %." } }, official: null);
        Add("FOL125", "PrecedingInvoices", good with { PrecedingInvoices = [new("1"), new("2")] }, official: BrokenInvoice.Schema);
        return list;
    }

    private static List<BrokenInvoice> Create()
    {
        var good = EInvoiceSamples.German();
        var (seller, buyer, line, payment) = (good.Seller, good.Buyer, good.Lines[1], good.Payment!);
        var twoRates = good with { Lines = [line, line with { Vat = Reduced }] };
        var list = new List<BrokenInvoice>();

        void Official(string code, string hint, Invoice invoice, string name = "") => list.Add(new(code, hint, invoice, name, code));
        void Other(string code, string? official, string hint, Invoice invoice, string name = "") => list.Add(new(code, hint, invoice, name, official));
        Invoice With(Vat vat) => good with { Lines = [line with { Vat = vat }] };
        Invoice Line(InvoiceLine changed) => good with { Lines = [line, changed] };

        // What every invoice needs.
        Other("BR-02", BrokenInvoice.Schema, "Number", good with { Number = " " });
        Official("BR-06", "Seller.Name", good with { Seller = seller with { Name = "" } });
        Official("BR-07", "Buyer.Name", good with { Buyer = buyer with { Name = "" } });
        Other("BR-16", BrokenInvoice.Schema, "Lines", good with { Lines = [] });
        Other("BR-25", BrokenInvoice.Schema, "Lines[1].Name", Line(line with { Name = "" }));
        Official("BR-CO-26", "Seller.VatId", good with { Seller = seller with { VatId = null, TaxNumber = "1/2" } });
        Official("BR-CO-25", "Payment.DueDate", good with { Payment = null });
        Official("BR-CO-25", "Payment.Terms", good with { Kind = InvoiceKind.CreditNote, PrecedingInvoices = [new("1")] }, "credit note");
        Official("BR-55", "PrecedingInvoices[0].Number", good with { PrecedingInvoices = [new(" ")] });

        // Codes.
        Official("BR-CL-14", "Seller.Address.Country", good with { Seller = seller with { Address = seller.Address with { Country = "UK" } } }, "seller");
        Other("BR-CL-14", BrokenInvoice.Schema, "Buyer.Address.Country", good with { Buyer = buyer with { Address = buyer.Address with { Country = "" } } }, "buyer");
        Official("BR-CL-14", "DeliveryPlace.Address.Country", good with { DeliveryPlace = new(new("a", "b", "c", "DEU")) }, "delivery place");
        Other("BR-CL-04", null, "Currency", good with { Currency = "EURO" });
        Official("BR-CL-04", "Currency", good with { Currency = "ABC" }, "not in the list");
        Official("BR-CL-23", "Lines[1].Unit", Line(line with { Unit = Unit.Other("9ZZ", "Stk.") }));
        Official("BR-CL-25", "Seller.ElectronicAddress", good with { Seller = seller with { ElectronicAddress = new("a@b.example", "MAIL") } });
        Official("BR-CL-11", "Buyer.CompanyId", good with { Buyer = buyer with { CompanyId = new("123", "9999") } });
        Official("BR-CL-22", "VATEX-1", With(Vat.Exempt("Because", "VATEX-1")));
        Official("BR-CL-08", "Notes[0]", good with { Notes = [new("Text", "ZZZZ")] });
        Official("BR-CO-09", "Seller.VatId", good with { Seller = seller with { VatId = "123456789" } }, "seller");
        Official("BR-CO-09", "Buyer.VatId", good with { Buyer = buyer with { VatId = "QQ1" } }, "buyer");

        // Lines, periods, discounts and charges.
        Official("BR-27", "Lines[1]", Line(line with { UnitPrice = -1 }));
        Official("BR-29", "Period", good with { Period = new(new(2026, 12, 2), new(2026, 12, 1)) });
        Official("BR-30", "Lines[1].Period", Line(line with { Period = new(new(2026, 12, 2), new(2026, 12, 1)) }));
        Official("BR-CO-19", "Period", good with { Period = new(null, null) });
        Official("BR-CO-20", "Lines[1].Period", Line(line with { Period = new(null, null) }));
        Official("BR-33", "Discounts[0]", good with { Discounts = [Adjustment.Percent(0.1m, " ")] });
        Official("BR-38", "Charges[0]", good with { Charges = [Adjustment.Fixed(1, "", Full)] });
        Official("BR-42", "Lines[1].Discounts[0]", Line(line with { Discounts = [Adjustment.Fixed(1, "")] }));
        Official("BR-44", "Lines[1].Charges[0]", Line(line with { Charges = [Adjustment.Percent(0.1m, "")] }));
        // These cannot even be calculated, so there is no file that the official rules could look at.
        Other("BR-32", null, "Discounts", twoRates with { Discounts = [Adjustment.Fixed(1, "Gutschein")] });
        Other("BR-37", null, "Charges", twoRates with { Charges = [Adjustment.Fixed(1, "Porto")] });

        // VAT.
        var unknown = seller with { VatId = null, Number = "L1" };
        Official("BR-S-02", "Seller.VatId", good with { Seller = unknown });
        Official("BR-Z-02", "Seller.VatId", With(Vat.Zero) with { Seller = unknown });
        Official("BR-E-02", "Seller.VatId", With(Vat.Exempt("Because")) with { Seller = unknown });
        Official("BR-AE-03", "Buyer.VatId", good with { Buyer = buyer with { VatId = null }, Discounts = [Adjustment.Fixed(1, "a", Vat.ReverseCharge)] });
        Official("BR-AE-04", "Buyer.VatId", good with { Buyer = buyer with { VatId = null }, Charges = [Adjustment.Fixed(1, "a", Vat.ReverseCharge)] });
        Official("BR-E-01", "Vat.Exempt", good with { Lines = [line with { Vat = Vat.Exempt("One") }, line with { Vat = Vat.Exempt("Two") }] });
        Official("BR-E-10", "Vat.Exempt", With(Vat.Exempt(" ")));
        Official("BR-AE-02", "Seller.VatId", With(Vat.ReverseCharge) with { Seller = unknown }, "seller");
        Official("BR-AE-02", "Buyer.VatId", With(Vat.ReverseCharge) with { Buyer = buyer with { VatId = null } }, "buyer");
        var abroad = new DeliveryPlace(new("Weg 1", "1010", "Wien", "AT"));
        Official("BR-IC-02", "Seller.VatId", With(Vat.IntraEuSupply) with { DeliveryPlace = abroad, Seller = unknown with { TaxNumber = "1/2" } }, "seller");
        Official("BR-IC-02", "Buyer.VatId", With(Vat.IntraEuSupply) with { DeliveryPlace = abroad, Buyer = buyer with { VatId = null } }, "buyer");
        Official("BR-IC-11", "DeliveryDate", With(Vat.IntraEuSupply) with { DeliveryPlace = abroad, DeliveryDate = null });
        Official("BR-IC-12", "DeliveryPlace", With(Vat.IntraEuSupply));
        Official("BR-G-02", "Seller.VatId", With(Vat.Export) with { Seller = unknown with { TaxNumber = "1/2" } });
        Official("BR-O-02", "Seller.VatId", With(Vat.OutsideScope("Because")) with { Buyer = buyer with { VatId = null } }, "seller");
        Official("BR-O-02", "Buyer.VatId", With(Vat.OutsideScope("Because")) with { Seller = unknown }, "buyer");
        // The code alone would be enough for the official rules, but Folikon always writes the one for "outside the scope".
        Other("BR-O-10", null, "Vat.OutsideScope", With(Vat.OutsideScope("")) with { Seller = unknown, Buyer = buyer with { VatId = null } });
        Official("BR-O-11", "Vat.OutsideScope", good with { Seller = unknown with { TaxNumber = "1/2" }, Buyer = buyer with { VatId = null }, Lines = [line, line with { Vat = Vat.OutsideScope("Because") }] });

        // Payment.
        Other("BR-50", null, "Payment.Iban", good with { Payment = payment with { Iban = null } });
        Other("FOL101", null, "Payment.Iban", good with { Payment = payment with { Iban = "DE88 3704 0044 0532 0130 00" } }, "check digits");
        Other("FOL101", null, "Payment.Iban", good with { Payment = payment with { Iban = "DE89" } }, "too short");
        Other("FOL101", null, "Payment.Iban", good with { Payment = payment with { Iban = "1234567890123456" } }, "no country");
        Other("FOL104", null, "Payment.EarlyPayments", good with { Payment = payment with { Terms = "Sofort" } });
        Other("FOL106", null, "Payment.Terms", good with { Culture = "it-IT" });

        // Money that the seller collects.
        var (debit, card, iban) = (EInvoiceSamples.DirectDebit(), EInvoiceSamples.Card(), payment.Iban);
        Invoice Debit(DirectDebit changed) => debit with { Payment = debit.Payment! with { DirectDebit = changed } };
        var account = debit.Payment!.DirectDebit!;
        EarlyPayment[] early = [new(good.Date.AddDays(7), 0.02m)];
        Other("FOL130", null, "Payment.Iban and Payment.DirectDebit are both set", debit with { Payment = debit.Payment with { Iban = iban } }, "transfer and direct debit");
        Other("FOL130", null, "Payment.Iban and Payment.Card are both set", card with { Payment = card.Payment! with { Iban = iban, Bic = payment.Bic } }, "transfer and card");
        Other("FOL130", null, "Payment.Iban and Payment.DirectDebit and Payment.Card are all set", debit with { Payment = debit.Payment with { Iban = iban, Card = new("1234") } }, "all three");
        Other("FOL131", null, "Payment.DirectDebit.CreditorId", Debit(account with { CreditorId = "98ZZZ09999999999" }), "no country");
        Other("FOL131", null, "Payment.DirectDebit.CreditorId", Debit(account with { CreditorId = "DE98ZZZ" + new string('0', 29) }), "too long");
        Other("FOL131", null, "Payment.DirectDebit.MandateReference", Debit(account with { MandateReference = new('1', 36) }), "long mandate");
        Other("FOL131", null, "Payment.DirectDebit.MandateReference", Debit(account with { MandateReference = "Mandat Größe" }), "mandate with accents");
        Other("FOL131", null, "Payment.DirectDebit.MandateReference", Debit(account with { MandateReference = "M-1\nM-2" }), "mandate with a line break");
        Other("FOL133", null, "Discounts", debit with { Payment = debit.Payment with { EarlyPayments = early } }, "direct debit");
        Other("FOL133", null, "Discounts", card with { Payment = card.Payment with { EarlyPayments = early, Terms = "Now" } }, "card with terms");
        Other("FOL133", null, "Discounts", debit with { Culture = "it-IT", Payment = debit.Payment with { EarlyPayments = early } }, "other language");
        Other("FOL101", null, "Payment.DirectDebit.Iban", Debit(account with { Iban = "DE88 3704 0044 0532 0130 00" }), "buyer");
        Other("FOL108", null, "Payment.DirectDebit.MandateReference", Debit(account with { MandateReference = " " }), "mandate");
        Other("FOL108", null, "Payment.DirectDebit.CreditorId", Debit(account with { CreditorId = "" }) with { Currency = "CHF" }, "creditor");
        Other("FOL103", null, "Payment.DirectDebit.MandateReference", Debit(account with { MandateReference = "a\u0002b" }) with { Currency = "CHF" }, "mandate");
        Other("FOL103", null, "Payment.Card.Holder", card with { Payment = card.Payment with { Card = new("1234") { Holder = "a\u0002b" } } }, "card");
        Other("BR-50", null, "Leave them out", debit with { Payment = debit.Payment with { Bic = payment.Bic } }, "direct debit");
        Official("BR-CO-25", "when you collect the money", debit with { Payment = debit.Payment with { DueDate = null } }, "direct debit");

        // Things that no rule number exists for.
        Other("FOL102", null, "Lines[1].Quantity", Line(line with { Quantity = 1_000_000_000_001 }), "quantity");
        Other("FOL102", null, "Lines[1].UnitPrice", Line(line with { UnitPrice = decimal.MaxValue }), "price");
        Other("FOL102", null, "Prepaid", good with { Prepaid = decimal.MinValue }, "prepaid");
        Other("FOL102", null, "PriceQuantity", good with { Lines = [.. Enumerable.Repeat(line with { UnitPrice = 1_000_000_000_000, Quantity = 1_000_000_000_000, PriceQuantity = 0.0001m }, 10)] }, "price quantity");
        Other("FOL102", null, "Discounts[0]", Line(line with { Discounts = [Adjustment.Fixed(2_000_000_000_000, "a")] }), "discount");
        Other("FOL103", null, "Lines[1].Description", Line(line with { Description = "a\u0002b" }));
        Other("FOL103", null, "SupportingDocuments[0]", good with { SupportingDocuments = [new("a.pdf", [1], "a\u0001b")] }, "document");
        // Mustang does not know this rule. Readers of the PDF could not tell the files apart either.
        Other("BR-DE-22", null, "SupportingDocuments[1]", good with { SupportingDocuments = [new("a.pdf", [1]), new("A.PDF", [1])] });
        Other("FOL105", null, "Lines[1].Discounts[0]", Line(line with { Discounts = [Adjustment.Percent(0.1m, "a", Reduced)] }));
        Other("FOL107", null, "Culture", good with { Culture = "xx-YY" });
        Other("FOL108", null, "Notes[0].Text", good with { Notes = [new(" ")] }, "note");
        Other("FOL108", null, "Seller.CompanyId", good with { Seller = seller with { CompanyId = new("") } }, "company");
        Other("FOL108", null, "Buyer.ElectronicAddress", good with { Buyer = buyer with { ElectronicAddress = new(" ", "EM") } }, "address");
        Other("FOL109", null, "Date", good with { Date = default }, "invoice");
        Other("FOL109", null, "Lines[1].Period", Line(line with { Period = new(default(DateOnly), null) }), "period");
        Other("FOL109", null, "Payment.EarlyPayments[0]", good with { Payment = payment with { EarlyPayments = [new(new(26, 1, 7), 0.02m)] } }, "early payment");
        Other("FOL113", null, "Prepaid", good with { Prepaid = -100 });
        Other("FOL114", null, "Discounts[0]", good with { Discounts = [Adjustment.Percent(0.1m, "Rabatt", Vat.Standard(0.2m))] }, "discount");
        Other("FOL114", null, "Charges[0]", good with { Charges = [Adjustment.Percent(0.1m, "Porto", Vat.Zero)] }, "charge");
        Other("FOL115", null, "Lines[1].Quantity", Line(line with { Quantity = 20 / 60m }), "quantity");
        Other("FOL115", null, "Lines[1].PriceQuantity", Line(line with { PriceQuantity = 0.12345m }), "price quantity");
        Other("FOL115", null, "Lines[1].UnitPrice", Line(line with { UnitPrice = 100 / 3m }), "price");
        return list;
    }

    private static List<BrokenInvoice> CreateFrench()
    {
        var good = EInvoiceSamples.French(6);
        var (seller, buyer, france, payment) = (good.Seller, good.Buyer, good.France!, good.Payment!);
        var list = new List<BrokenInvoice>();
        void Add(string code, string hint, Invoice invoice, string name = "", string? official = "same") => list.Add(new(code, hint, invoice, name, official == "same" ? code : official));

        Add("BR-FR-01", "Number", good with { Number = new string('1', 36) });
        Add("BR-FR-02", "Number", good with { Number = "2026 1" });
        Add("BR-FR-02", "PrecedingInvoices[0]", good with { PrecedingInvoices = [new("A#1", good.Date)] }, "earlier invoice");
        Add("BR-FR-03", "Date", good with { Date = new(1999, 12, 31) }, "invoice");
        Add("BR-FR-03", "Payment.DueDate", good with { Payment = payment with { DueDate = new(2100, 1, 1) } }, "due date");
        Add("BR-FR-05", "LatePaymentPenalties", good with { France = france with { LatePaymentPenalties = " " } }, "penalties", official: null);
        Add("BR-FR-05", "RecoveryCosts", good with { France = france with { RecoveryCosts = "" } }, "costs", official: null);
        Add("BR-FR-06", "PMD", good with { Notes = [new("a", "PMD"), new("b", "PMD")] });
        Add("BR-FR-08", "Framework", good with { France = france with { Framework = "X1" } });
        Add("BR-FR-10", "Seller.CompanyId", good with { Seller = seller with { CompanyId = null } }, "none");
        Add("BR-FR-10", "Seller.CompanyId", good with { Seller = seller with { CompanyId = CompanyId.Siren("12345678") } }, "too short");
        Add("BR-FR-10", "Seller.CompanyId", good with { Seller = seller with { CompanyId = new("123456789") } }, "other register", official: null);
        Add("BR-FR-32", "Buyer.CompanyId", good with { Buyer = buyer with { CompanyId = CompanyId.Siren("98765432A") } });
        Add("BR-FR-12", "Buyer.ElectronicAddress", good with { Buyer = buyer with { ElectronicAddress = null } });
        Add("BR-FR-13", "Seller.ElectronicAddress", good with { Seller = seller with { ElectronicAddress = null } });
        Add("BR-FR-16", "19", good with { Lines = [good.Lines[0] with { Vat = Vat.Standard(0.19m) }] });
        Add("BR-FR-20", "Notes[0]", good with { Notes = [new("Business", "BAR")] });
        Add("BR-FR-21", "Buyer.ElectronicAddress", good with { Notes = [new("B2B", "BAR")], Buyer = buyer with { ElectronicAddress = ElectronicAddress.French("111222333") } });
        Add("BR-FR-23", "Buyer.ElectronicAddress", good with { Buyer = buyer with { ElectronicAddress = ElectronicAddress.French("987654321_é") } });
        Add("BR-FR-25", "Seller.ElectronicAddress", good with { Seller = seller with { ElectronicAddress = ElectronicAddress.French("123456789_" + new string('a', 120)) } });
        Add("BR-FR-DEC-03", "Lines[0].UnitPrice", good with { Lines = [good.Lines[0] with { UnitPrice = 0.0123456m }] });
        var credit = good with { Kind = InvoiceKind.CreditNote, Payment = new() { Terms = "Nous vous rembourserons." } };
        Add("BR-FR-CO-05", "PrecedingInvoices", credit, "no invoice");
        Add("BR-FR-CO-05", "PrecedingInvoices", credit with { PrecedingInvoices = [new("2026-0300")] }, "no date");
        Add("BR-FR-CO-07", "Payment.DueDate", good with { Payment = payment with { DueDate = good.Date.AddDays(-1) } });
        Add("BR-FR-CO-12", "Currency", good with { Currency = "CHF" });
        Add("FOL123", "SupportingDocuments", good with { SupportingDocuments = [new("a.pdf", [1], "Heures")] }, official: "BR-FR-17");
        // Platforms want to know when it was paid, and that it really was.
        Add("BR-FR-CO-09", "France.PaidOn", good with { Prepaid = good.GetTotals().Gross }, "no date");
        Add("BR-FR-CO-09", "Prepaid", good with { France = france with { Framework = "M2", PaidOn = good.Date } }, "not paid");
        Add("BR-FR-CO-09", "Prepaid", good with { France = france with { PaidOn = good.Date } }, "date without payment", official: null);
        return list;
    }
}
