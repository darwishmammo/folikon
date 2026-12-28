using System.Globalization;
using Folikon.Core.Documents;
using Folikon.Layout.Blocks;
using Folikon.Layout.Text;

namespace Folikon.Layout.Pages;

/// <summary>What all pages have in common. Sizes are in points.</summary>
/// <param name="Header">Repeated at the top of each page. Screen readers skip it.</param>
/// <param name="FirstHeader">Replaces the header on the first page. An empty block means no header there.</param>
/// <param name="Footer">Repeated at the bottom of each page.</param>
/// <param name="Gap">The distance between header or footer and the content.</param>
/// <param name="ShowOutlines">Draws a thin line around each block, to see why something is where it is.</param>
internal sealed record PageTemplate(double Width, double Height, Edges Margins, Block? Header, Block? FirstHeader, Block? Footer, double Gap, bool ShowOutlines = false);

/// <summary>
/// Divides a document into pages and draws them one after another. If something shows the number of
/// pages, the rest of the document is first laid out without drawing to find it.
/// </summary>
internal sealed class DocumentLayout
{
    /// <summary>Half an inch. With less, hardly any content fits, and a document could get thousands of pages.</summary>
    private const double MinBodyHeight = 36;

    private const int MaxAttempts = 5;

    private readonly Block _body;
    private readonly PageTemplate _template;
    private readonly LayoutContext _context;

    public DocumentLayout(Block body, PageTemplate template, LayoutContext context)
    {
        (_body, _template, _context) = (body, template, context);
        context.ShowsOutlines = template.ShowOutlines;
    }

    /// <summary>A page before it is drawn. Rest is what follows on the next one.</summary>
    private readonly record struct LaidOutPage(Fragment? Header, Fragment? Footer, Fragment Body, double BodyTop, Block? Rest);

    /// <summary>Finds the number of pages without drawing.</summary>
    public int CountPages() => CountFrom(_body, 1);

    /// <summary>Draws all pages and finishes the document. Each page is sent as soon as the next one begins.</summary>
    public void Write(DocumentWriter writer)
    {
        foreach (var _ in Draw(writer)) writer.Flush();
        writer.Finish();
    }

    /// <inheritdoc cref="Write"/>
    public async Task WriteAsync(DocumentWriter writer, CancellationToken ct)
    {
        foreach (var _ in Draw(writer))
        {
            ct.ThrowIfCancellationRequested();
            await writer.FlushAsync(ct).ConfigureAwait(false);
        }
        await writer.FinishAsync(ct).ConfigureAwait(false);
    }

    private IEnumerable<int> Draw(DocumentWriter writer)
    {
        // This also checks the order of the headings, while nothing has been sent yet.
        _body.AddStructure(writer.Root);
        _context.PageCount = null;
        var number = 1;
        for (Block? rest = _body; rest is not null; number++)
        {
            LaidOutPage page;
            try { page = LayOut(rest, number); }
            catch (PageCountNeededException)
            {
                _context.PageCount = CountFrom(rest, number);
                page = LayOut(rest, number);
            }

            var canvas = writer.BeginPage(_template.Width, _template.Height);
            var (left, top, bottom) = (_template.Margins.Left, _template.Margins.Top, _template.Height - _template.Margins.Bottom);
            canvas.Decoration = DecorationKind.Header;
            page.Header?.Draw(canvas, left, top);
            canvas.Decoration = DecorationKind.Layout;
            page.Body.Draw(canvas, left, page.BodyTop);
            canvas.Decoration = DecorationKind.Footer;
            page.Footer?.Draw(canvas, left, bottom - page.Footer.Height);
            canvas.Decoration = DecorationKind.Layout;
            rest = page.Rest;
            yield return number;
        }
        if (_context.PageCount is { } expected && expected != number - 1)
            throw new InvalidOperationException($"Folikon counted {expected} pages but drew {number - 1}. This is a bug in Folikon; please report it.");
    }

    private int CountFrom(Block rest, int number)
    {
        // One digit is right for most documents, and all numbers with one digit take about the same room.
        var assumed = Math.Max(9, number);
        _context.IsCounting = true;
        try
        {
            for (var attempt = 0; attempt < MaxAttempts; attempt++)
            {
                _context.WerePageDigitsUsed = false;
                var (count, margins, isShownInBody) = CountOnce(rest, number, assumed);
                var digits = count.ToString(CultureInfo.InvariantCulture).Length;
                var fitsContents = !_context.WerePageDigitsUsed || digits <= _context.PageDigits;
                if (fitsContents && (count == assumed || !isShownInBody && HaveSameMargins(number, count, margins))) return count;
                assumed = count;
                // Never fewer again, so that contents cannot go back and forth between two results.
                _context.PageDigits = Math.Max(_context.PageDigits, digits);
            }
        }
        finally { _context.IsCounting = false; }
        throw new DocumentException("The number of pages never settles: showing it changes the layout, which changes the number again. Give the text that shows it more room, so that a larger number does not need another line.");
    }

    private (int Count, List<double> Margins, bool IsShownInBody) CountOnce(Block rest, int number, int assumed)
    {
        _context.PageCount = assumed;
        var (margins, isShownInBody) = (new List<double>(), false);
        var pageOf = new Dictionary<Anchor, int>();
        for (Block? next = rest; next is not null; number++)
        {
            var (header, footer) = Margins(number);
            _context.WasPageCountUsed = false;
            var page = LayOut(next, number, header, footer);
            isShownInBody |= _context.WasPageCountUsed;
            margins.Add((header?.Height ?? 0) + (footer?.Height ?? 0));
            // Only now, because blocks are often placed several times before a page is right.
            if (_context.Headings.Count > 0) FindHeadings(page.Body, number, pageOf);
            next = page.Rest;
        }
        _context.SetPages(pageOf);
        return (number - 1, margins, isShownInBody);
    }

    private static void FindHeadings(Fragment fragment, int number, Dictionary<Anchor, int> pageOf)
    {
        if (fragment.Anchor is { HeadingLevel: > 0 } heading) pageOf.TryAdd(heading, number);
        foreach (var part in fragment.Parts) FindHeadings(part, number, pageOf);
    }

    /// <summary>True if headers and footers are as high with the real number of pages as with the assumed one.</summary>
    private bool HaveSameMargins(int first, int count, List<double> margins)
    {
        _context.PageCount = count;
        for (var i = 0; i < margins.Count; i++)
        {
            var (header, footer) = Margins(first + i);
            if (Math.Abs((header?.Height ?? 0) + (footer?.Height ?? 0) - margins[i]) > Space.Tolerance) return false;
        }
        return true;
    }

    private LaidOutPage LayOut(Block rest, int number)
    {
        var (header, footer) = Margins(number);
        return LayOut(rest, number, header, footer);
    }

    private (Fragment? Header, Fragment? Footer) Margins(int number)
    {
        _context.PageNumber = number;
        return (PlaceWhole(number == 1 ? _template.FirstHeader ?? _template.Header : _template.Header, "header"), PlaceWhole(_template.Footer, "footer"));
    }

    private LaidOutPage LayOut(Block rest, int number, Fragment? header, Fragment? footer)
    {
        double top = _template.Margins.Top + RoomFor(header), room = RoomBetween(header, footer);
        var isLargest = !IsNextPageLarger(number, room);
        if (room < (isLargest ? MinBodyHeight : 0))
        {
            throw new DocumentException(string.Create(CultureInfo.InvariantCulture,
                $"Page {number} has only {Math.Max(0, room):0.#} points of height for its content. The page is {_template.Height:0.#} points high, its margins take {_template.Margins.Vertical:0.#}, the header {header?.Height ?? 0:0.#} and the footer {footer?.Height ?? 0:0.#}. Make one of these smaller, or the page larger."));
        }
        var (part, next) = rest.Place(new(ContentWidth, room, isLargest) { IsAtTop = true }, _context);
        if (isLargest && (part is null || part.Height <= 0 && next is not null))
            throw new DocumentException($"Nothing fits on page {number}, so the document would never end. The problem is near {rest.Description}. Make its content smaller, or the page larger.");
        return new(header, footer, part ?? new EmptyFragment(0), top, next);
    }

    /// <summary>True for a first page with a header that is higher than those of the other pages. What does not fit there can wait.</summary>
    private bool IsNextPageLarger(int number, double room)
    {
        if (number != 1 || _template.FirstHeader is null) return false;
        var (pageNumber, wasUsed) = (_context.PageNumber, _context.WasPageCountUsed);
        var (header, footer) = Margins(number + 1);
        (_context.PageNumber, _context.WasPageCountUsed) = (pageNumber, wasUsed);
        return RoomBetween(header, footer) > room + Space.Tolerance;
    }

    private double RoomBetween(Fragment? header, Fragment? footer) => _template.Height - _template.Margins.Vertical - RoomFor(header) - RoomFor(footer);

    private double ContentWidth => _template.Width - _template.Margins.Horizontal;

    private double RoomFor(Fragment? margin) => margin is { Height: > 0 } ? margin.Height + _template.Gap : 0;

    private Fragment? PlaceWhole(Block? block, string name)
    {
        if (block is null) return null;
        var (part, rest) = block.Place(new(ContentWidth, _template.Height - _template.Margins.Vertical, IsFresh: true), _context);
        return rest is null ? part : throw new DocumentException($"The {name} is higher than a whole page. Use less or smaller content in it.");
    }
}
