using System.Text;
using Folikon.Core.Objects;

namespace Folikon.Core.Documents;

/// <summary>Where a link leads.</summary>
internal abstract record LinkTarget
{
    private LinkTarget() { }

    /// <summary>An address on the web, or one that starts with "mailto:" or the like.</summary>
    internal sealed record Web(string Uri) : LinkTarget;

    /// <summary>A place in the document that <see cref="PageCanvas.AddDestination"/> has given a name.</summary>
    internal sealed record Place(string Name) : LinkTarget;

    /// <summary>Adds what a reader does when somebody clicks on the link.</summary>
    internal void AddTo(PdfDictionary annotation)
    {
        if (this is Place place) annotation["Dest"] = PdfString.FromText(place.Name);
        else if (this is Web web) annotation["A"] = new PdfDictionary { ["S"] = new PdfName("URI"), ["URI"] = PdfString.FromText(ToAscii(web.Uri)) };
    }

    /// <summary>The PDF standard only allows ASCII in addresses. Browsers show the original letters again.</summary>
    internal static string ToAscii(string uri)
    {
        if (uri.All(c => c is > ' ' and <= '~')) return uri;
        var ascii = new StringBuilder(uri.Length + 16);
        foreach (var b in Encoding.UTF8.GetBytes(uri))
        {
            if (b is > (byte)' ' and <= (byte)'~') ascii.Append((char)b);
            else ascii.Append('%').Append(Convert.ToHexString([b]));
        }
        return ascii.ToString();
    }
}
