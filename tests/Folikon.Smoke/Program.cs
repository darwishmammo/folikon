// Writes every sample document and prints its SHA-256, one line each, so that platforms can be compared.
//   Folikon.Smoke [folder]     also saves the PDFs in the folder
using System.Security.Cryptography;
using Folikon.Tests.Shared;

foreach (var (name, write) in SampleDocuments.All)
{
    var pdf = new MemoryStream();
    write(pdf);
    Console.WriteLine($"{name} {Convert.ToHexString(SHA256.HashData(pdf.ToArray()))}");
    if (args.Length > 0) File.WriteAllBytes(Path.Combine(Directory.CreateDirectory(args[0]).FullName, name + ".pdf"), pdf.ToArray());
}
