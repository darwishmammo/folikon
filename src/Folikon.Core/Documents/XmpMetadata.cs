using System.Globalization;
using System.Reflection;
using System.Text;
using Folikon.Core.Objects;

namespace Folikon.Core.Documents;

/// <summary>
/// Writes the document's properties twice, as PDF expects: as XMP, which the standards rely on,
/// and as the older information dictionary, from which many viewers take the window title.
/// </summary>
internal static class XmpMetadata
{
    /// <summary>With the end of a pre-release, such as "-rc.1", so that a file tells which version made it.</summary>
    private static readonly string Producer = $"Folikon {typeof(XmpMetadata).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion}";

    public static PdfDictionary BuildInfo(DocumentProperties p)
    {
        var offset = p.Created.Offset;
        var date = PdfString.FromText(string.Create(CultureInfo.InvariantCulture,
            $"D:{p.Created:yyyyMMddHHmmss}{(offset < TimeSpan.Zero ? '-' : '+')}{offset:hh}'{offset:mm}'"));
        var info = new PdfDictionary { ["Title"] = PdfString.FromText(p.Title!) };
        if (!string.IsNullOrEmpty(p.Author)) info["Author"] = PdfString.FromText(p.Author);
        if (!string.IsNullOrEmpty(p.Subject)) info["Subject"] = PdfString.FromText(p.Subject);
        if (p.Keywords.Count > 0) info["Keywords"] = PdfString.FromText(Join(p.Keywords));
        info["Producer"] = PdfString.FromText(Producer);
        info["CreationDate"] = date;
        info["ModDate"] = date;
        return info;
    }

    public static byte[] BuildXmp(DocumentProperties p)
    {
        var date = p.Created.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
        var optional = "";
        if (!string.IsNullOrEmpty(p.Author))
            optional += $"\n   <dc:creator><rdf:Seq><rdf:li>{Escape(p.Author)}</rdf:li></rdf:Seq></dc:creator>";
        if (!string.IsNullOrEmpty(p.Subject))
            optional += $"\n   <dc:description><rdf:Alt><rdf:li xml:lang=\"x-default\">{Escape(p.Subject)}</rdf:li></rdf:Alt></dc:description>";
        if (p.Keywords.Count > 0)
            optional += $"\n   <pdf:Keywords>{Escape(Join(p.Keywords))}</pdf:Keywords>";

        // PDF/A only knows its own metadata, so everything else has to be declared as an extension: the PDF/UA marker, and what others need.
        string values = "", schemas = "";
        foreach (var extension in p.Extensions)
        {
            values += $"\n  <rdf:Description rdf:about=\"\"\n    xmlns:{extension.Prefix}=\"{Escape(extension.NamespaceUri)}\">";
            foreach (var v in extension.Values) values += $"\n   <{extension.Prefix}:{v.Name}>{Escape(v.Value)}</{extension.Prefix}:{v.Name}>";
            values += "\n  </rdf:Description>";
            schemas += $"\n     <rdf:li rdf:parseType=\"Resource\">\n      <pdfaSchema:schema>{Escape(extension.Name)}</pdfaSchema:schema>\n      <pdfaSchema:namespaceURI>{Escape(extension.NamespaceUri)}</pdfaSchema:namespaceURI>" +
                $"\n      <pdfaSchema:prefix>{extension.Prefix}</pdfaSchema:prefix>\n      <pdfaSchema:property>\n       <rdf:Seq>";
            foreach (var v in extension.Values)
            {
                schemas += $"\n        <rdf:li rdf:parseType=\"Resource\">\n         <pdfaProperty:name>{v.Name}</pdfaProperty:name>\n         <pdfaProperty:valueType>Text</pdfaProperty:valueType>" +
                    $"\n         <pdfaProperty:category>external</pdfaProperty:category>\n         <pdfaProperty:description>{Escape(v.Description)}</pdfaProperty:description>\n        </rdf:li>";
            }
            schemas += "\n       </rdf:Seq>\n      </pdfaSchema:property>\n     </rdf:li>";
        }
        return Encoding.UTF8.GetBytes($"""
            <?xpacket begin="{'\uFEFF'}" id="W5M0MpCehiHzreSzNTczkc9d"?>
            <x:xmpmeta xmlns:x="adobe:ns:meta/">
             <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
              <rdf:Description rdf:about=""
                xmlns:dc="http://purl.org/dc/elements/1.1/"
                xmlns:xmp="http://ns.adobe.com/xap/1.0/"
                xmlns:pdf="http://ns.adobe.com/pdf/1.3/"
                xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/"
                xmlns:pdfuaid="http://www.aiim.org/pdfua/ns/id/">
               <pdfaid:part>3</pdfaid:part>
               <pdfaid:conformance>A</pdfaid:conformance>
               <pdfuaid:part>1</pdfuaid:part>
               <dc:title><rdf:Alt><rdf:li xml:lang="x-default">{Escape(p.Title!)}</rdf:li></rdf:Alt></dc:title>
               <dc:language><rdf:Bag><rdf:li>{Escape(p.Language!)}</rdf:li></rdf:Bag></dc:language>{optional}
               <xmp:CreateDate>{date}</xmp:CreateDate>
               <xmp:ModifyDate>{date}</xmp:ModifyDate>
               <pdf:Producer>{Producer}</pdf:Producer>
              </rdf:Description>{values}
              <rdf:Description rdf:about=""
                xmlns:pdfaExtension="http://www.aiim.org/pdfa/ns/extension/"
                xmlns:pdfaSchema="http://www.aiim.org/pdfa/ns/schema#"
                xmlns:pdfaProperty="http://www.aiim.org/pdfa/ns/property#">
               <pdfaExtension:schemas>
                <rdf:Bag>
                 <rdf:li rdf:parseType="Resource">
                  <pdfaSchema:schema>PDF/UA identification schema</pdfaSchema:schema>
                  <pdfaSchema:namespaceURI>http://www.aiim.org/pdfua/ns/id/</pdfaSchema:namespaceURI>
                  <pdfaSchema:prefix>pdfuaid</pdfaSchema:prefix>
                  <pdfaSchema:property>
                   <rdf:Seq>
                    <rdf:li rdf:parseType="Resource">
                     <pdfaProperty:name>part</pdfaProperty:name>
                     <pdfaProperty:valueType>Integer</pdfaProperty:valueType>
                     <pdfaProperty:category>internal</pdfaProperty:category>
                     <pdfaProperty:description>Part of ISO 14289 to which the document conforms</pdfaProperty:description>
                    </rdf:li>
                   </rdf:Seq>
                  </pdfaSchema:property>
                 </rdf:li>{schemas}
                </rdf:Bag>
               </pdfaExtension:schemas>
              </rdf:Description>
             </rdf:RDF>
            </x:xmpmeta>
            <?xpacket end="w"?>
            """.ReplaceLineEndings("\n"));
    }

    public static string Join(IReadOnlyList<string> keywords) => string.Join(", ", keywords);

    private static string Escape(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal);
}
