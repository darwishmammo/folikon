// Writes every sample document and prints its SHA-256, one line each, so that platforms can be compared.
//   Folikon.Smoke [folder]     also saves the PDFs in the folder
using System.Security.Cryptography;
using Folikon.Samples;
using Folikon.Tests.Shared;

var samples = SampleDocuments.All.Concat(new Dictionary<string, Action<Stream>>
{
    ["invoice-de"] = InvoiceSample.German(5).Save,
    ["invoice-de-60-lines"] = InvoiceSample.German(60).Save,
    ["invoice-fr-300-lines"] = InvoiceSample.French(300).Save,
});
foreach (var (name, write) in samples)
{
    var pdf = new MemoryStream();
    write(pdf);
    Console.WriteLine($"{name} {Convert.ToHexString(SHA256.HashData(pdf.ToArray()))}");
    if (args.Length > 0) File.WriteAllBytes(Path.Combine(Directory.CreateDirectory(args[0]).FullName, name + ".pdf"), pdf.ToArray());
}
