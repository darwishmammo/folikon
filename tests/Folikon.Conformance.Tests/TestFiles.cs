using System.Text;

namespace Folikon.Conformance.Tests;

internal static class TestDirectory
{
    public static string Create() =>
        Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "output", Guid.NewGuid().ToString("N"))).FullName;
}

/// <summary>A valid, empty, untagged one-page PDF: readable, but neither PDF/A nor PDF/UA.</summary>
internal static class MinimalPdf
{
    public static string Write(string directory)
    {
        string[] objects =
        [
            "<</Type/Catalog/Pages 2 0 R>>",
            "<</Type/Pages/Kids[3 0 R]/Count 1>>",
            "<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]>>",
        ];
        var pdf = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(pdf.Length);
            pdf.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        var xref = pdf.Length;
        pdf.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets) pdf.Append($"{offset:D10} 00000 n \n");
        pdf.Append($"trailer\n<</Size {objects.Length + 1}/Root 1 0 R>>\nstartxref\n{xref}\n%%EOF\n");

        var path = Path.Combine(directory, "minimal.pdf");
        File.WriteAllBytes(path, Encoding.ASCII.GetBytes(pdf.ToString()));
        return path;
    }
}
