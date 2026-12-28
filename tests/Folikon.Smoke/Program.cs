// Writes every sample document and prints its SHA-256, one line each, so that platforms can be compared.
//   Folikon.Smoke [folder]     also saves the PDFs in the folder
using System.Security.Cryptography;
using Folikon.EInvoice;
using Folikon.Samples;
using Folikon.Tests.Shared;

var samples = SampleDocuments.All.Concat(new Dictionary<string, Action<Stream>>
{
    ["invoice-de"] = InvoiceSample.German(5).Save,
    ["invoice-de-60-lines"] = InvoiceSample.German(60).Save,
    ["invoice-fr-300-lines"] = InvoiceSample.French(300).Save,
    ["einvoice-de"] = Save(EInvoiceSamples.German()),
    ["einvoice-fr-300-lines"] = Save(EInvoiceSamples.French()),
    ["einvoice-en-credit-note"] = Save(EInvoiceSamples.EnglishCreditNote()),
    ["einvoice-everything"] = Save(EInvoiceSamples.Everything()),
    ["report"] = ReportSample.Create().Save,
    ["eu-languages-report"] = LanguagesSample.Create().Save,
});
foreach (var (name, write) in samples)
{
    var pdf = new MemoryStream();
    write(pdf);
    Console.WriteLine($"{name} {Convert.ToHexString(SHA256.HashData(pdf.ToArray()))}");
    if (args.Length > 0) File.WriteAllBytes(Path.Combine(Directory.CreateDirectory(args[0]).FullName, name + ".pdf"), pdf.ToArray());
}

static Action<Stream> Save(Invoice invoice) => stream => invoice.SavePdf(stream, new InvoiceDesign { Created = new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero) });
