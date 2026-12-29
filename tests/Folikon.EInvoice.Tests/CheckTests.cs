using System.Reflection;
using Folikon.Samples;
using static Folikon.EInvoice.Tests.ModelTests;

namespace Folikon.EInvoice.Tests;

public class CheckTests
{
    public static IEnumerable<TheoryDataRow<int>> Mistakes => BrokenInvoices.All.Select((b, i) => new TheoryDataRow<int>(i) { TestDisplayName = $"{b.Code} {b.Name}".Trim() });

    [Theory, MemberData(nameof(Mistakes))]
    public void Each_mistake_is_reported_with_its_rule(int index)
    {
        var (code, hint, invoice, _, _) = BrokenInvoices.All[index];
        var errors = invoice.Check().Where(p => !p.IsWarning).ToList();

        Assert.Equal(code, Assert.Single(errors).Code);
        Assert.Contains(hint, errors[0].Message);
        var exception = Assert.Throws<InvoiceException>(() => invoice.ToXml());
        Assert.Equal(errors, exception.Problems);
        Assert.StartsWith($"{code}: ", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_samples_have_no_problems() =>
        Assert.All([EInvoiceSamples.German(), EInvoiceSamples.French(), EInvoiceSamples.EnglishCreditNote(), EInvoiceSamples.Everything()], i => Assert.Empty(i.Check()));

    [Fact]
    public void All_problems_are_reported_at_once()
    {
        var invoice = Example with { Number = "", Currency = "XXY", Payment = null, Lines = [Example.Lines[0] with { UnitPrice = -1 }] };
        Assert.Equal(["BR-02", "BR-27", "BR-CL-04"], invoice.Check().Select(p => p.Code).Order(StringComparer.Ordinal));
        Assert.Equal(3, Assert.Throws<InvoiceException>(() => invoice.ToXml()).Message.Split('\n').Length);
    }

    [Fact]
    public void Things_to_look_at_do_not_stop_the_invoice()
    {
        var credit = EInvoiceSamples.EnglishCreditNote() with { PrecedingInvoices = [] };
        var warning = Assert.Single(credit.Check());
        Assert.Equal(("FOL110", true), (warning.Code, warning.IsWarning));
        Assert.Contains("PrecedingInvoices", warning.Message);

        var undated = Example with { DeliveryDate = null };
        Assert.Equal("FOL111", Assert.Single(undated.Check()).Code);
        Assert.Contains("§ 14", undated.Check()[0].Message);
        Assert.Empty((undated with { Period = new(new(2026, 12, 1), null) }).Check());
        Assert.NotEmpty(undated.ToXml());
        Assert.NotEmpty(credit.ToXml());
    }

    /// <summary>
    /// A credit note is often made as a copy of its invoice, and a paid invoice as well. Only the terms are used then, so nothing
    /// else about paying can be wrong.
    /// </summary>
    [Fact]
    public void Copies_can_keep_discounts_that_nobody_needs()
    {
        var good = EInvoiceSamples.German();
        var paid = good with { Prepaid = good.GetTotals().Gross };
        var credit = good with { Kind = InvoiceKind.CreditNote, PrecedingInvoices = [new(good.Number)] };
        Assert.NotEmpty(good.Payment!.EarlyPayments);

        Assert.Equal("BR-CO-25", Assert.Single(credit.Check()).Code);
        Assert.Empty((credit with { Payment = good.Payment with { Terms = "Wir überweisen den Betrag." } }).Check());
        Assert.Empty(paid.Check());
        Assert.Empty((paid with { Payment = good.Payment with { Terms = "Bereits bezahlt." } }).Check());
        Assert.Empty((paid with { Culture = "nl-NL" }).Check());
        // Something is still due, so the discounts would be lost without a word.
        Assert.Equal("FOL104", Assert.Single((good with { Payment = good.Payment with { Terms = "Bald." } }).Check()).Code);
        Assert.Equal("FOL106", Assert.Single((good with { Culture = "nl-NL" }).Check()).Code);
    }

    /// <summary>The data are the same as without the discounts. In France, a note would otherwise call the terms a discount.</summary>
    [Fact]
    public void Discounts_that_nobody_needs_are_not_written()
    {
        Assert.All([EInvoiceSamples.German(), EInvoiceSamples.French()], good =>
        {
            var copy = good with { Payment = new() { Terms = "abc", EarlyPayments = [new(good.Date.AddDays(10), 0.02m)] } };
            var paid = copy with { Prepaid = good.GetTotals().Gross, France = good.France is { } france ? france with { PaidOn = good.Date } : null };
            Assert.All([paid, copy with { Kind = InvoiceKind.CreditNote, Prepaid = 0, PrecedingInvoices = [new("1", good.Date)] }], i =>
            {
                Assert.Empty(i.Check());
                Assert.Equal((i with { Payment = new() { Terms = "abc" } }).ToXml(), i.ToXml());
            });
        });
    }

    /// <summary>The page would then say the opposite of the amounts, or make no sense.</summary>
    [Fact]
    public void Contradictions_are_pointed_out()
    {
        var good = EInvoiceSamples.German();
        var (line, payment) = (good.Lines[1], good.Payment!);
        AssertWarning("FOL116", "Payment.DueDate", good with { Payment = new() { DueDate = good.Date.AddDays(-1) } });
        AssertWarning("FOL117", "Payment.EarlyPayments[0]", good with { Payment = payment with { EarlyPayments = [new(payment.DueDate!.Value.AddDays(1), 0.02m)] } });
        AssertWarning("FOL117", "Payment.EarlyPayments[0]", good with { Payment = payment with { EarlyPayments = [new(good.Date.AddDays(-1), 0.02m)] } });
        AssertWarning("FOL118", "Lines[0].Discounts[0]", good with { Lines = [line with { Discounts = [Adjustment.Fixed(-5, "Rabatt")] }] });
        AssertWarning("FOL118", "Charges[0]", good with { Charges = [Adjustment.Fixed(-5, "Porto", line.Vat)] });
        AssertWarning("FOL118", "Lines[0].Discounts[0]", good with { Payment = null, Lines = [line with { Quantity = -1, Discounts = [Adjustment.Fixed(5, "Rabatt")] }] });
        AssertWarning("FOL119", "Quantity", EInvoiceSamples.EnglishCreditNote() with { Lines = [EInvoiceSamples.EnglishCreditNote().Lines[0] with { Quantity = -12 }] });

        // The usual way to make a credit note is a copy, which keeps what was paid.
        AssertWarning("FOL122", "Prepaid", EInvoiceSamples.EnglishCreditNote() with { Prepaid = 2544 });

        // Taking back something with its discount is right.
        Assert.Empty((good with { Payment = null, Lines = [line with { Quantity = -1, Discounts = [Adjustment.Fixed(-5, "Rabatt"), Adjustment.Percent(0.1m, "Rabatt")] }] }).Check());
        Assert.Empty((good with { Payment = new() { DueDate = good.Date, EarlyPayments = [new(good.Date, 0.02m)] } }).Check());

        static void AssertWarning(string code, string hint, Invoice invoice)
        {
            var problem = Assert.Single(invoice.Check());
            Assert.Equal((code, true), (problem.Code, problem.IsWarning));
            Assert.Contains(hint, problem.Message);
        }
    }

    /// <summary>In Germany, many small businesses have no VAT ID. The standard still wants something that identifies the seller.</summary>
    [Fact]
    public void Sellers_with_only_a_tax_number_are_told_what_to_do()
    {
        var small = EInvoiceSamples.German() with
        {
            Seller = EInvoiceSamples.German().Seller with { VatId = null, TaxNumber = "22/815/08154" },
            Lines = [EInvoiceSamples.German().Lines[1] with { Vat = Vat.Exempt("Kein Ausweis von Umsatzsteuer, da Kleinunternehmer gemäß § 19 UStG") }],
        };
        var error = Assert.Single(small.Check());
        Assert.Equal("BR-CO-26", error.Code);
        Assert.Contains("only have a tax number", error.Message);
        Assert.Contains("Seller.Number", error.Message);
        Assert.Empty((small with { Seller = small.Seller with { Number = small.Seller.TaxNumber } }).Check());
    }

    /// <summary>The number is the title of the document and stands in many places that have one line.</summary>
    [Theory, InlineData("1\n2"), InlineData("1\r\n2"), InlineData("1\u20282")]
    public void A_line_break_in_the_number_is_an_error(string number)
    {
        var error = Assert.Single((Example with { Number = number }).Check());
        Assert.Equal(("FOL103", false), (error.Code, error.IsWarning));
        Assert.Contains("Number ", error.Message);
        Assert.Contains("line break", error.Message);
    }

    [Fact]
    public void Accounts_without_an_iban_are_not_called_a_typing_mistake()
    {
        string Message(string account) => Assert.Single((Example with { Payment = Example.Payment! with { Iban = account } }).Check()).Message;
        Assert.Contains("Payment.Terms", Message("021000021 123456789"));
        Assert.DoesNotContain("typing mistake", Message("021000021 123456789"));
        Assert.Contains("typing mistake", Message("DE88 3704 0044 0532 0130 00"));
    }

    [Theory, InlineData("EL123456789"), InlineData("XI123456789"), InlineData("ATU12345678")]
    public void Special_country_codes_are_accepted(string vatId) => Assert.Empty((Example with { Buyer = Example.Buyer with { VatId = vatId } }).Check());

    [Theory, InlineData("GB29 NWBK 6016 1331 9268 19"), InlineData("NO93 8601 1117 947"), InlineData("MT84 MALT 0110 0001 2345 MTLC AST0 01S")]
    public void Accounts_of_other_countries_are_accepted(string iban) => Assert.Empty((Example with { Payment = Example.Payment! with { Iban = iban } }).Check());

    /// <summary>Goes through every text that the model has, so that none is forgotten when something is added.</summary>
    [Fact]
    public void Characters_that_xml_cannot_hold_are_found_everywhere()
    {
        var everything = EInvoiceSamples.Everything() with { Payment = EInvoiceSamples.Everything().Payment! with { Terms = "Terms", EarlyPayments = [] } };
        var french = EInvoiceSamples.French(1) with { France = EInvoiceSamples.French(1).France! with { EarlyPayment = "Rien" } };
        Assert.Empty(everything.Check().Concat(french.Check()));
        var places = new List<string>();
        foreach (var (place, broken) in Break(everything, "").Concat(Break(french, "")))
        {
            places.Add(place);
            var found = ((Invoice)broken).Check().FirstOrDefault(p => p.Code == "FOL103");
            Assert.True(found is not null, $"{place} was not checked.");
            Assert.Contains($"{place} ", found.Message);
            Assert.Contains("U+0002", found.Message);
        }
        Assert.True(places.Count > 60, $"Only {places.Count} texts were found: {string.Join(", ", places)}");
    }

    /// <summary>Copies of an object, each with a wrong character in another text.</summary>
    private static IEnumerable<(string Place, object Broken)> Break(object value, string path)
    {
        // These cannot be copied with changes, so new ones are made.
        if (value is Unit unit) return [];
        if (value is Vat vat) return vat.Category == "E" ? [("Vat.Exempt", Vat.Exempt("a\u0002"))] : [];
        if (value is Adjustment a) return [($"{path[..^1]}", a.Fraction is { } f ? Adjustment.Percent(f, "a\u0002", a.Vat) : Adjustment.Fixed(a.Amount!.Value, "a\u0002", a.Vat))];

        return value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.CanWrite).SelectMany(property => property.GetValue(value) switch
        {
            // Codes are compared with a list, which does not contain such characters.
            string when property.Name is "Culture" or "Currency" or "Country" or "Scheme" or "Subject" or "Iban" or "Framework" => [],
            string => [($"{path}{property.Name}", Copy(property, "a\u0002b"))],
            Period or null or DateOnly or decimal or Enum => [],
            System.Collections.IList items => items.Cast<object>().Index().SelectMany(item => Break(item.Item, $"{path}{property.Name}[{item.Index}].").Select(b => (b.Place, Copy(property, Replace(items, item.Index, b.Broken))))),
            var part => Break(part, $"{path}{property.Name}.").Select(b => (b.Place, Copy(property, b.Broken))),
        });

        object Copy(PropertyInfo property, object changed)
        {
            var copy = value.GetType().GetMethod("<Clone>$")!.Invoke(value, null)!;
            property.SetValue(copy, changed);
            return copy;
        }

        static object Replace(System.Collections.IList items, int index, object changed)
        {
            var type = items.GetType().GetInterfaces().First(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IReadOnlyList<>)).GetGenericArguments()[0];
            var copy = Array.CreateInstance(type, items.Count);
            items.CopyTo(copy, 0);
            copy.SetValue(changed, index);
            return copy;
        }
    }
}
