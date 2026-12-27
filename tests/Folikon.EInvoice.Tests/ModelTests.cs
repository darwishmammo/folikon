using System.Reflection;
using Folikon.EInvoice.Design;
using Folikon.EInvoice.Xml;

namespace Folikon.EInvoice.Tests;

public class ModelTests
{
    [Fact]
    public void A_rate_is_a_fraction()
    {
        AssertRefused("0.19", () => Vat.Standard(19m));
        AssertRefused("Vat.Zero", () => Vat.Standard(0));
        AssertRefused("0.19", () => Vat.Standard(-0.19m));
        AssertRefused("0.1", () => Adjustment.Percent(10m, "Discount"));
        AssertRefused("0.1", () => Adjustment.Percent(0, "Discount"));
        AssertRefused("0.02", () => new EarlyPayment(new(2027, 1, 7), 2m));
        AssertRefused("0.02", () => new EarlyPayment(new(2027, 1, 7), 0));
        Assert.Equal((0.19m, "S"), (Vat.Standard(0.19m).Rate, Vat.Standard(0.19m).Category));

        static void AssertRefused(string hint, Func<object> create) => Assert.Contains(hint, Assert.Throws<ArgumentOutOfRangeException>(create).Message);
    }

    [Fact]
    public void Kinds_of_vat_have_their_official_codes()
    {
        Vat[] all = [Vat.Standard(0.2m), Vat.Zero, Vat.ReverseCharge, Vat.IntraEuSupply, Vat.Export, Vat.Exempt("Because", "vatex-eu-132"), Vat.OutsideScope("Not here")];
        Assert.Equal(["S", "Z", "AE", "K", "G", "E", "O"], all.Select(v => v.Category));
        Assert.Equal([null, null, "VATEX-EU-AE", "VATEX-EU-IC", "VATEX-EU-G", "VATEX-EU-132", "VATEX-EU-O"], all.Select(v => v.ReasonCode));
        Assert.Equal(["Because", "Not here"], all.Where(v => v.Reason is not null).Select(v => v.Reason));
        Assert.Equal(Vat.Standard(0.19m), Vat.Standard(0.190m));
    }

    [Fact]
    public void Every_built_in_unit_is_in_the_official_list()
    {
        var units = typeof(Unit).GetProperties(BindingFlags.Public | BindingFlags.Static).Select(p => (p.Name, Unit: (Unit)p.GetValue(null)!)).ToList();
        Assert.Equal(20, units.Count);
        Assert.All(units, u => Assert.True(CodeLists.IsUnit(u.Unit.Code), u.Name));
        Assert.Equal(units.Count, units.Select(u => u.Unit.Code).Distinct().Count());
    }

    [Theory]
    [InlineData("de", "1", "Stück", "Tag"), InlineData("de", "2", "Stück", "Tage"), InlineData("de", "-1", "Stück", "Tag"), InlineData("de", "0.5", "Stück", "Tage")]
    [InlineData("fr", "1", "pièce", "jour"), InlineData("fr", "1.5", "pièce", "jour"), InlineData("fr", "2", "pièces", "jours"), InlineData("fr", "-2", "pièces", "jours"), InlineData("fr", "0", "pièce", "jour")]
    [InlineData("en", "1", "piece", "day"), InlineData("en", "2", "pieces", "days"), InlineData("en", "0", "pieces", "days")]
    public void Units_are_written_as_people_say_them(string language, string quantity, string piece, string day)
    {
        var number = decimal.Parse(quantity, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal((piece, day), (Unit.Piece.LabelIn(language, number), Unit.Day.LabelIn(language, number)));
    }

    [Fact]
    public void Other_units_need_a_name_for_the_reader()
    {
        var centimetre = Unit.Other("CMT", "cm");
        Assert.Equal(("CMT", "cm"), (centimetre.Code, centimetre.LabelIn("fr", 2)));
        Assert.Contains("CMT", Assert.Throws<ArgumentException>(() => Unit.Other("CMT", " ")).Message);
    }

    [Fact]
    public void The_official_lists_are_complete()
    {
        Assert.Equal([251, 178, 2162, 103, 246, 106, 401],
            new[] { CodeLists.Countries, CodeLists.Currencies, CodeLists.Units, CodeLists.AddressSchemes, CodeLists.CompanySchemes, CodeLists.Exemptions, CodeLists.NoteSubjects }.Select(l => l.Count));
        Assert.True(CodeLists.IsCountry("DE") && CodeLists.IsCurrency("EUR") && CodeLists.IsUnit("H87") && CodeLists.IsAddressScheme("EM") && CodeLists.IsCompanyScheme("0002") && CodeLists.IsExemption("VATEX-EU-AE") && CodeLists.IsNoteSubject("PMT"));
        Assert.False(CodeLists.IsCountry("de") || CodeLists.IsCountry("") || CodeLists.IsCurrency("EUR|") || CodeLists.IsUnit("|"));

        foreach (var language in new[] { "de", "fr", "en" }) Assert.All(CodeLists.Countries, c => Assert.True(CountryNames.Get(c, language).Length > 2, c));
        Assert.Equal(("Kosovo", "Irlande du Nord", "Netherlands"), (CountryNames.Get("1A", "de"), CountryNames.Get("XI", "fr"), CountryNames.Get("NL", "en")));
    }

    [Fact]
    public void A_credit_note_can_be_made_from_an_invoice()
    {
        var invoice = Example;
        var credit = invoice with { Kind = InvoiceKind.CreditNote, Number = "G-1", PrecedingInvoices = [new(invoice.Number, invoice.Date)] };
        Assert.Equal((InvoiceKind.Invoice, "2026-1", 0), (invoice.Kind, invoice.Number, invoice.PrecedingInvoices.Count));
        Assert.Equal((InvoiceKind.CreditNote, "G-1", "2026-1"), (credit.Kind, credit.Number, credit.PrecedingInvoices[0].Number));
        Assert.Same(invoice.Seller, credit.Seller);
    }

    [Fact]
    public void Later_changes_to_a_list_have_no_effect()
    {
        List<InvoiceLine> lines = [.. Example.Lines];
        var invoice = Example with { Lines = lines };
        lines.Clear();
        Assert.Single(invoice.Lines);
        Assert.False(invoice.Lines is List<InvoiceLine> or InvoiceLine[]);
    }

    [Fact]
    public void Empty_texts_count_as_not_given_and_codes_are_tidied()
    {
        var seller = Example.Seller with { VatId = " de 123 456 789 ", Phone = "", Email = "  ", ContactName = " Ann " };
        Assert.Equal(("DE123456789", null, null, "Ann"), (seller.VatId, seller.Phone, seller.Email, seller.ContactName));
        Assert.Equal("DE89370400440532013000", new Payment { Iban = "de89 3704 0044 0532 0130 00" }.Iban);
        Assert.Equal(("A", "DE", null), (new Address(" A ", "", "", "de").Line1, new Address("A", "", "", "de").Country, (new Address("A", "", "", "DE") with { Line2 = " " }).Line2));
        Assert.Equal("EUR", (Example with { Currency = "eur" }).Currency);
    }

    [Fact]
    public void Addresses_are_not_changed() => Assert.Equal(("987654321_abc-Def", "0225"), (ElectronicAddress.French(" 987 654 321_abc-Def ").Value, ElectronicAddress.French("1").Scheme));

    [Fact]
    public void Missing_parts_are_refused_when_they_are_set()
    {
        Assert.Equal("Lines", Assert.Throws<ArgumentNullException>(() => Example with { Lines = null! }).ParamName);
        Assert.Contains("Lines[1]", Assert.Throws<ArgumentNullException>(() => Example with { Lines = [Example.Lines[0], null!] }).ParamName);
        Assert.Equal("Seller", Assert.Throws<ArgumentNullException>(() => Example with { Seller = null! }).ParamName);
        Assert.Equal("Name", Assert.Throws<ArgumentNullException>(() => Example.Buyer with { Name = null! }).ParamName);
        Assert.Contains("above 0", Assert.Throws<ArgumentOutOfRangeException>(() => Example.Lines[0] with { PriceQuantity = 0 }).Message);
    }

    internal static Invoice Example => new()
    {
        Number = "2026-1",
        Date = new(2026, 12, 28),
        Culture = "de-DE",
        Seller = new() { Name = "Seller GmbH", Address = new("Weg 1", "50667", "Köln", "DE"), VatId = "DE123456789" },
        Buyer = new() { Name = "Buyer AG", Address = new("Allee 2", "10115", "Berlin", "DE") },
        DeliveryDate = new(2026, 12, 21),
        Lines = [new("Bolt", 2, Unit.Piece, 10, Vat.Standard(0.19m))],
        Payment = new() { DueDate = new(2027, 1, 27) },
    };
}
