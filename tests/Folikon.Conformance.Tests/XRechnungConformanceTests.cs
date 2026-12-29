using System.Text;
using System.Text.RegularExpressions;
using Folikon.EInvoice;
using Folikon.Samples;

namespace Folikon.Conformance.Tests;

/// <summary>Checks XRechnungen with the validator of KoSIT, which German authorities use as well.</summary>
public class XRechnungConformanceTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>Otherwise all other tests here would prove nothing. The file is made by hand from the data of a ZUGFeRD invoice.</summary>
    [Fact]
    public async Task The_validator_tells_right_from_wrong()
    {
        var folder = TestDirectory.Create();
        var invoice = EInvoiceSamples.German();
        invoice = invoice with
        {
            Seller = invoice.Seller with { ContactName = "Anna Muster", ElectronicAddress = ElectronicAddress.Email("rechnung@muster.example") },
            Buyer = invoice.Buyer with { ElectronicAddress = ElectronicAddress.Email("post@gross.example") },
            References = new() { Buyer = "K-1" },
        };
        var good = Encoding.UTF8.GetString(invoice.ToXml())
            .Replace("urn:cen.eu:en16931:2017<", "urn:cen.eu:en16931:2017#compliant#urn:xeinkauf.de:kosit:xrechnung_3.0<", StringComparison.Ordinal)
            .Replace("<ram:GuidelineSpecifiedDocumentContextParameter>", "<ram:BusinessProcessSpecifiedDocumentContextParameter><ram:ID>urn:fdc:peppol.eu:2017:poacc:billing:01:1.0</ram:ID></ram:BusinessProcessSpecifiedDocumentContextParameter><ram:GuidelineSpecifiedDocumentContextParameter>", StringComparison.Ordinal);
        File.WriteAllText(Path.Combine(folder, "good.xml"), good);
        File.WriteAllText(Path.Combine(folder, "no-reference.xml"), Regex.Replace(good, "<ram:BuyerReference>.*?</ram:BuyerReference>", ""));
        File.WriteAllText(Path.Combine(folder, "schema.xml"), good.Replace("<ram:TypeCode>380</ram:TypeCode>", "<ram:Unknown>380</ram:Unknown>", StringComparison.Ordinal));

        var results = (await Kosit.ValidateAsync(folder, Cancellation)).ToDictionary(r => r.File);

        Assert.Equal(3, results.Count);
        Assert.True(results["good.xml"].IsAccepted, string.Join("\n", results["good.xml"].Messages));
        Assert.Empty(results["good.xml"].Codes);
        Assert.False(results["no-reference.xml"].IsAccepted);
        Assert.Equal(["BR-DE-15"], results["no-reference.xml"].Codes);
        Assert.False(results["schema.xml"].IsAccepted);
        Assert.Contains(":Unknown}", string.Concat(results["schema.xml"].Messages));
    }
}
