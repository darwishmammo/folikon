using System.IO.Compression;
using System.Text;
using UglyToad.PdfPig.Tokens;

namespace Folikon.Core.Tests;

/// <summary>Looks inside a finished PDF with PdfPig, so that tests do not depend on Folikon's own classes.</summary>
internal sealed class PdfInspector(byte[] file) : IDisposable
{
    public UglyToad.PdfPig.PdfDocument Pdf { get; } = UglyToad.PdfPig.PdfDocument.Open(file);

    public DictionaryToken Catalog => Pdf.Structure.Catalog.CatalogDictionary;

    /// <summary>Follows references until it finds the value itself.</summary>
    public IToken Resolve(IToken token)
    {
        while (token is IndirectReferenceToken reference) token = Pdf.Structure.GetObject(reference.Data).Data;
        return token;
    }

    /// <summary>Follows a path such as "Resources/Font/F1" through dictionaries, streams and arrays.</summary>
    public IToken Get(IToken start, string path)
    {
        var token = Resolve(start);
        foreach (var step in path.Split('/'))
        {
            token = Resolve(token switch
            {
                DictionaryToken dictionary => dictionary.Data[step],
                StreamToken stream => stream.StreamDictionary.Data[step],
                ArrayToken array => array.Data[int.Parse(step)],
                _ => throw new InvalidOperationException($"Cannot look up '{step}' in {token}."),
            });
        }
        return token;
    }

    public T Get<T>(IToken start, string path) where T : IToken => Assert.IsType<T>(Get(start, path));

    public string Name(IToken start, string path) => Get<NameToken>(start, path).Data;

    public double Number(IToken start, string path) => Get<NumericToken>(start, path).Double;

    public static byte[] Content(StreamToken stream)
    {
        if (!stream.StreamDictionary.Data.ContainsKey("Filter")) return stream.Data.ToArray();
        using var zlib = new ZLibStream(new MemoryStream(stream.Data.ToArray()), CompressionMode.Decompress);
        var result = new MemoryStream();
        zlib.CopyTo(result);
        return result.ToArray();
    }

    public static string Text(StreamToken stream) => Encoding.Latin1.GetString(Content(stream));

    public void Dispose() => Pdf.Dispose();
}
