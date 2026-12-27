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

        // Things that no rule number exists for.
        Other("FOL102", null, "Lines[1].Quantity", Line(line with { Quantity = 1_000_000_000_001 }), "quantity");
        Other("FOL102", null, "Lines[1].UnitPrice", Line(line with { UnitPrice = decimal.MaxValue }), "price");
        Other("FOL102", null, "Prepaid", good with { Prepaid = decimal.MinValue }, "prepaid");
        Other("FOL102", null, "PriceQuantity", Line(line with { UnitPrice = 1_000_000_000_000, Quantity = 1_000_000_000_000, PriceQuantity = 0.0000000000001m }), "price quantity");
        Other("FOL102", null, "Discounts[0]", Line(line with { Discounts = [Adjustment.Fixed(2_000_000_000_000, "a")] }), "discount");
        Other("FOL103", null, "Lines[1].Description", Line(line with { Description = "a\u0002b" }));
        Other("FOL105", null, "Lines[1].Discounts[0]", Line(line with { Discounts = [Adjustment.Percent(0.1m, "a", Reduced)] }));
        Other("FOL107", null, "Culture", good with { Culture = "xx-YY" });
        Other("FOL108", null, "Notes[0].Text", good with { Notes = [new(" ")] }, "note");
        Other("FOL108", null, "Seller.CompanyId", good with { Seller = seller with { CompanyId = new("") } }, "company");
        Other("FOL108", null, "Buyer.ElectronicAddress", good with { Buyer = buyer with { ElectronicAddress = new(" ", "EM") } }, "address");
        return list;
    }
}
