namespace Folikon.Samples.Guide;

/// <summary>
/// The code of the guide in docs/guide. The tests compare it with what the pages show, run it, and make the pictures.
/// Each sample saves its document in a folder, which the pages leave out: they show Save("quote.pdf").
/// </summary>
internal static class GuideSamples
{
    public static IReadOnlyDictionary<string, Func<string, PdfDocument>> All { get; } = new Dictionary<string, Func<string, PdfDocument>>(StringComparer.Ordinal)
    {
        ["getting-started"] = GettingStarted.Quote,
        ["text"] = TextSample.Create,
        ["tables"] = TableSamples.Typed,
        ["tables-free"] = TableSamples.Free,
        ["pages"] = PagesSample.Create,
        ["images"] = ImagesSample.Create,
        ["fonts"] = FontsSample.Create,
        ["e-invoices"] = EInvoiceSample.ReadyMade,
        ["e-invoices-own"] = EInvoiceSample.OwnLayout,
        ["e-invoices-collected"] = EInvoiceSample.Collected,
        ["e-invoices-authority"] = EInvoiceSample.Authority,
    };
}
