using System.Globalization;
using System.Xml.Linq;
using Folikon.Core.Tests;
using Folikon.EInvoice.Design;

namespace Folikon.EInvoice.Tests;

/// <summary>
/// Compares the data inside a PDF with what people can read on its pages. The specification demands that nothing is
/// only in the data (BR-HYBRID-17), and no validator checks it.
/// </summary>
internal static class PageCheck
{
    /// <summary>What does not have to be on the page, and why.</summary>
    private static readonly Dictionary<string, string> Exceptions = new()
    {
        ["GuidelineSpecifiedDocumentContextParameter/ID"] = "names the format for programs",
        ["BusinessProcessSpecifiedDocumentContextParameter/ID"] = "tells French platforms what to do with the invoice",
        ["TypeCode"] = "a code; the title and the layout say the same",
        ["CategoryCode"] = "a code; the rate and the reason say the same",
        ["ExemptionReasonCode"] = "a code; the reason says the same",
        ["SubjectCode"] = "a code that sorts notes for programs",
        ["InvoiceCurrencyCode"] = "a code; every amount has the sign of its currency",
        ["Indicator"] = "tells discounts from charges, which the words on the page do",
        ["URIUniversalCommunication/URIID"] = "an address for programs",
        ["SpecifiedProcuringProject/Name"] = "repeats the number, because the schema asks for it",
        ["SpecifiedTradeAllowanceCharge/BasisAmount"] = "what a percentage refers to; the result is on the page",
        ["AllowanceTotalAmount"] = "the sum of discounts that are on the page",
        ["ChargeTotalAmount"] = "the sum of charges that are on the page",
        ["TaxTotalAmount"] = "the sum of the VAT that is on the page for each rate",
        ["AttachmentBinaryObject"] = "the file itself, which is attached to the PDF as well",
    };

    /// <summary>The values in the data that cannot be found on the pages.</summary>
    public static IReadOnlyList<string> FindMissing(Invoice invoice, byte[] pdf)
    {
        using var inspector = new PdfInspector(pdf);
        var page = Squeeze(string.Concat(inspector.Pdf.GetPages().Select(p => p.Text)));
        var formats = Formats.For(invoice.Culture);
        var language = Labels.Get(invoice.Culture)!.Language;
        var xml = XDocument.Load(new MemoryStream(invoice.ToXml()));
        var isDomestic = xml.Descendants().Where(e => e.Name.LocalName == "CountryID").Select(e => e.Value).Distinct().Count() == 1;

        var missing = new List<string>();
        foreach (var element in xml.Descendants().Where(e => !e.HasElements && e.Value.Length > 0))
        {
            var (name, path) = (element.Name.LocalName, $"{element.Parent!.Name.LocalName}/{element.Name.LocalName}");
            if (Exceptions.ContainsKey(name) || Exceptions.ContainsKey(path)) continue;
            if (name == "CountryID" && isDomestic) continue;
            // Something outside the scope of VAT has no row with a rate and an amount of VAT, only a reason.
            if (path == "ApplicableTradeTax/CalculatedAmount" && element.Parent.Elements().Any(e => e.Name.LocalName == "CategoryCode" && e.Value == "O")) continue;
            var number = decimal.TryParse(element.Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
            var expected = name switch
            {
                "DateTimeString" => formats.Date(DateOnly.ParseExact(element.Value, "yyyyMMdd", CultureInfo.InvariantCulture)),
                "ChargeAmount" => formats.Money(number, invoice.Currency, Math.Max(formats.Decimals(invoice.Currency), Decimals(number))),
                "TotalPrepaidAmount" => formats.Money(-number, invoice.Currency),
                // The page calls it a credit, which needs no sign.
                "DuePayableAmount" when number < 0 && invoice.Kind == InvoiceKind.Invoice => formats.Money(-number, invoice.Currency),
                "ActualAmount" when path.StartsWith("SpecifiedTradeAllowanceCharge", StringComparison.Ordinal) && element.Parent.Parent!.Name.LocalName == "ApplicableHeaderTradeSettlement" =>
                    formats.Money(element.Parent.Elements().First().Value.Trim() == "false" ? -number : number, invoice.Currency),
                "CalculationPercent" or "RateApplicablePercent" => formats.Percent(number / 100),
                "BilledQuantity" or "BasisQuantity" => formats.Number(number),
                "CountryID" => CountryNames.Get(element.Value, language),
                _ when name.EndsWith("Amount", StringComparison.Ordinal) => formats.Money(number, invoice.Currency),
                _ => element.Value,
            };
            if (!page.Contains(Squeeze(expected), StringComparison.Ordinal)) missing.Add($"{path}: {expected}");
        }
        return missing;
    }

    /// <summary>Without any spaces, because lines can end anywhere.</summary>
    public static string Squeeze(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c)));

    private static int Decimals(decimal value) => (value / 1.0000000000000000000000000000m).Scale;
}
