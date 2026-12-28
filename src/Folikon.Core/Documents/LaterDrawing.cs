using Folikon.Core.Objects;

namespace Folikon.Core.Documents;

/// <summary>
/// A place on a page for decoration that is only known when all pages are there, such as "Page 1 of 9". The page can be sent
/// right away, and <see cref="DocumentWriter.Draw"/> fills the place before the end.
/// </summary>
internal sealed class LaterDrawing(PdfReference reference, int pageIndex, double width, double height, DecorationKind kind)
{
    internal PdfReference Reference => reference;
    internal int PageIndex => pageIndex;
    internal double Width => width;
    internal double Height => height;
    internal DecorationKind Kind => kind;
    internal bool IsDrawn { get; set; }
}
