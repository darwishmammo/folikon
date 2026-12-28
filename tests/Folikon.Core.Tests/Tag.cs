using System.Text;
using UglyToad.PdfPig.Tokens;

namespace Folikon.Core.Tests;

/// <summary>An element of the structure that screen readers follow, as it is in the file.</summary>
/// <param name="Type">Its name, such as "P".</param>
/// <param name="Element">Everything about it.</param>
/// <param name="Page">The page of its first own content, from 1, or 0 if it has none.</param>
/// <param name="Text">Its own text, without that of the elements inside it.</param>
/// <param name="Areas">The annotations that belong to it.</param>
internal sealed record Tag(string Type, DictionaryToken Element, int Page, string Text, IReadOnlyList<Tag> Children, IReadOnlyList<DictionaryToken> Areas)
{
    /// <summary>Its text with that of the elements inside it. In Folikon, these come before its own.</summary>
    public string AllText => string.Concat(Children.Select(c => c.AllText)) + Text;

    /// <summary>This element and all elements inside it, in reading order.</summary>
    public IEnumerable<Tag> All => Children.SelectMany(c => c.All).Prepend(this);

    public IEnumerable<Tag> OfType(string type) => All.Where(t => t.Type == type);

    /// <summary>For example "L(LI(Lbl[1.] LBody(P[a])))".</summary>
    public override string ToString() => Type + (Text.Length > 0 ? $"[{Text}]" : "") + (Children.Count > 0 ? $"({string.Join(" ", Children)})" : "");

    public static Tag Read(PdfInspector pdf)
    {
        var pages = pdf.Get<ArrayToken>(pdf.Catalog, "Pages/Kids").Data.Select(p => ((IndirectReferenceToken)p).Data).ToList();
        var contents = new Dictionary<(int Page, int Id), string>();
        foreach (var page in pdf.Pdf.GetPages())
            foreach (var content in page.GetMarkedContents().Where(c => c.MarkedContentIdentifier >= 0))
                contents.Add((page.Number, content.MarkedContentIdentifier), string.Concat(content.Letters.Select(l => l.Value)));
        return Read(pdf.Get(pdf.Catalog, "StructTreeRoot/K"));

        Tag Read(IToken token)
        {
            var element = (DictionaryToken)pdf.Resolve(token);
            var (first, text, children, areas) = (0, new StringBuilder(), new List<Tag>(), new List<DictionaryToken>());
            if (element.Data.TryGetValue("K", out var kids))
            {
                foreach (var kid in ((ArrayToken)pdf.Resolve(kids)).Data)
                {
                    if (kid is NumericToken id) Add(PageOf(element), id.Int);
                    else if (pdf.Resolve(kid) is not DictionaryToken other) continue;
                    else if (other.Data.ContainsKey("MCID")) Add(PageOf(other), (int)pdf.Number(other, "MCID"));
                    else if (other.Data.TryGetValue("Obj", out var area)) areas.Add((DictionaryToken)pdf.Resolve(area));
                    else children.Add(Read(other));
                }
            }
            return new(pdf.Name(element, "S"), element, first, text.ToString(), children, areas);

            void Add(int page, int id)
            {
                if (first == 0) first = page;
                text.Append(contents[(page, id)]);
            }
        }

        int PageOf(DictionaryToken element) => pages.IndexOf(((IndirectReferenceToken)element.Data["Pg"]).Data) + 1;
    }
}
