using System.Globalization;
using Folikon.Core.Documents;
using Folikon.Core.Drawing;
using Folikon.Layout.Blocks;
using Folikon.Layout.Text;

namespace Folikon.Layout.Pages;

/// <summary>
/// Divides a document into pages and draws them one after another. If something shows the number of
/// pages or the page of a heading, the rest of the document is first laid out without drawing to find it.
/// </summary>
internal sealed class DocumentLayout
{
    /// <summary>Half an inch. With less, hardly any content fits, and a document could get thousands of pages.</summary>
    private const double MinBodyHeight = 36;

    private const int MaxAttempts = 5;

    /// <summary>No document has fewer or more pages. If a footer has the same height with both, it has this height with every number between them.</summary>
    private const int LeastPages = 1, MostPages = 9_999_999;

    /// <summary>After this many headers and footers, the caller can send what is ready.</summary>
    private const int LaterAtOnce = 100;

    private readonly IReadOnlyList<Section> _sections;
    private readonly LayoutContext _context;
    private readonly List<LaterMargin> _later = [];

    /// <summary>The headings on the pages that are drawn. A table of contents at the end only needs these.</summary>
    private readonly Dictionary<Anchor, int> _drawnHeadings = [];

    public DocumentLayout(Block body, PageTemplate template, LayoutContext context) : this([new(body, template)], context) { }

    public DocumentLayout(IReadOnlyList<Section> sections, LayoutContext context)
    {
        (_sections, _context) = (sections, context);
        context.ShowsOutlines = sections.Any(s => s.Template.ShowOutlines);
    }

    /// <summary>Where a page begins.</summary>
    /// <param name="Section">The number of the section.</param>
    /// <param name="Rest">What is left of the section.</param>
    private readonly record struct Position(int Section, Block Rest);

    /// <summary>A header or footer.</summary>
    /// <param name="IsLater">True if it shows the number of pages, which is not known yet. It is as high as it will be with the real number.</param>
    private readonly record struct Margin(Fragment? Content, bool IsLater)
    {
        public double Height => Content?.Height ?? 0;
    }

    /// <summary>A page before it is drawn.</summary>
    /// <param name="Next">What follows on the next page.</param>
    /// <param name="ShowsPageCount">True if something in the body shows the number of pages.</param>
    private sealed record LaidOutPage(int Section, Margin Header, Margin Footer, Fragment Body, double BodyTop, Position? Next, bool ShowsPageCount)
    {
        public double MarginHeight => Header.Height + Footer.Height;
    }

    /// <summary>A header or footer that has a place on its page, but is drawn when the number of pages is known.</summary>
    private readonly record struct LaterMargin(LaterDrawing Place, PageTemplate Template, int Number, bool IsHeader);

    /// <summary>Finds the number of pages without drawing.</summary>
    public int CountPages() => CountFrom(Start(0), 1);

    /// <summary>Draws all pages and finishes the document. Each page is sent as soon as the next one begins.</summary>
    public void Write(DocumentWriter writer)
    {
        foreach (var _ in Draw(writer)) writer.Flush();
        writer.Finish();
    }

    /// <inheritdoc cref="Write"/>
    public async Task WriteAsync(DocumentWriter writer, CancellationToken ct)
    {
        _context.Cancellation = ct;
        foreach (var _ in Draw(writer))
        {
            ct.ThrowIfCancellationRequested();
            await writer.FlushAsync(ct).ConfigureAwait(false);
        }
        await writer.FinishAsync(ct).ConfigureAwait(false);
    }

    private Position Start(int section) => new(section, _sections[section].Body);

    private IEnumerable<int> Draw(DocumentWriter writer)
    {
        // This also checks the order of the headings, while nothing has been sent yet.
        foreach (var section in _sections) section.Body.AddStructure(writer.Root);
        foreach (var background in _sections.SelectMany(s => new[] { s.Template.FirstBackground, s.Template.Background }).Distinct())
            if (background?.Picture is VectorPicture picture) new PictureFonts(_context, background.TextStyle).Check(picture, background.Name);
        _context.PageCount = null;
        _context.SetPages(_drawnHeadings);
        var number = 1;
        for (Position? next = Start(0); next is { } position; number++)
        {
            LaidOutPage? page;
            try { page = LayOut(position, number); }
            catch (PageCountNeededException)
            {
                _context.PageCount = CountFrom(position, number);
                page = LayOut(position, number);
            }
            if (page is null) break;

            Draw(page, number, writer);
            if (_context.Headings.Count > 0) FindHeadings(page.Body, number, _drawnHeadings);
            next = page.Next;
            yield return number;
        }
        if (_context.PageCount is { } expected && expected != number - 1)
            throw new InvalidOperationException($"Folikon counted {expected} pages but drew {number - 1}. This is a bug in Folikon; please report it.");

        _context.PageCount = number - 1;
        foreach (var (i, later) in _later.Index())
        {
            var (header, footer) = Margins(later.Template, later.Number);
            writer.Draw(later.Place, canvas => DrawMargin(canvas, later.Template, (later.IsHeader ? header : footer).Content, later.IsHeader));
            if (i % LaterAtOnce == LaterAtOnce - 1) yield return number - 1;
        }
    }

    private void Draw(LaidOutPage page, int number, DocumentWriter writer)
    {
        var template = _sections[page.Section].Template;
        var canvas = writer.BeginPage(template.Width, template.Height);
        if ((number == 1 ? template.FirstBackground ?? template.Background : template.Background) is { Picture: { } picture } background)
        {
            var scale = Math.Min(template.Width / picture.Width, template.Height / picture.Height);
            var (width, height) = (scale * picture.Width, scale * picture.Height);
            canvas.DrawImage(null, picture, (template.Width - width) / 2, (template.Height - height) / 2, width, height, new PictureFonts(_context, background.TextStyle));
        }
        DrawOrReserve(page.Header, isHeader: true);
        page.Body.Draw(canvas, template.Margins.Left, page.BodyTop);
        DrawOrReserve(page.Footer, isHeader: false);

        void DrawOrReserve(Margin margin, bool isHeader)
        {
            var kind = isHeader ? DecorationKind.Header : DecorationKind.Footer;
            if (margin.IsLater)
            {
                _later.Add(new(canvas.ReserveDecoration(kind), template, number, isHeader));
                return;
            }
            canvas.Decoration = kind;
            DrawMargin(canvas, template, margin.Content, isHeader);
            canvas.Decoration = DecorationKind.Layout;
        }
    }

    private static void DrawMargin(PageCanvas canvas, PageTemplate template, Fragment? content, bool isHeader) =>
        content?.Draw(canvas, template.Margins.Left, isHeader ? template.Margins.Top : template.Height - template.Margins.Bottom - content.Height);

    private int CountFrom(Position start, int number)
    {
        // One digit is right for most documents, and all numbers with one digit take about the same room.
        var assumed = Math.Max(9, number);
        _context.IsCounting = true;
        try
        {
            for (var attempt = 0; attempt < MaxAttempts; attempt++)
            {
                _context.WerePageDigitsUsed = false;
                var pages = CountOnce(start, number, assumed);
                var count = number - 1 + pages.Count;
                var digits = count.ToString(CultureInfo.InvariantCulture).Length;
                var fitsContents = !_context.WerePageDigitsUsed || digits <= _context.PageDigits;
                if (fitsContents && (count == assumed || !pages.Exists(p => p.ShowsPageCount) && HaveSameMargins(number, count, pages))) return count;
                assumed = count;
                // Never fewer again, so that contents cannot go back and forth between two results.
                _context.PageDigits = Math.Max(_context.PageDigits, digits);
            }
        }
        finally { _context.IsCounting = false; }
        throw new DocumentException("The number of pages never settles: showing it changes the layout, which changes the number again. Give the text that shows it more room, so that a larger number does not need another line.");
    }

    /// <summary>What has to be remembered of each page while they are counted.</summary>
    private readonly record struct CountedPage(int Section, double MarginHeight, bool ShowsPageCount);

    private List<CountedPage> CountOnce(Position start, int number, int assumed)
    {
        _context.PageCount = assumed;
        var pages = new List<CountedPage>();
        var pageOf = new Dictionary<Anchor, int>(_drawnHeadings);
        for (Position? next = start; next is { } position; number++)
        {
            _context.Cancellation.ThrowIfCancellationRequested();
            if (LayOut(position, number) is not { } page) break;
            pages.Add(new(page.Section, page.MarginHeight, page.ShowsPageCount));
            // Only now, because blocks are often placed several times before a page is right.
            if (_context.Headings.Count > 0) FindHeadings(page.Body, number, pageOf);
            next = page.Next;
        }
        _context.SetPages(pageOf);
        return pages;
    }

    private static void FindHeadings(Fragment fragment, int number, Dictionary<Anchor, int> pageOf)
    {
        if (fragment.Anchor is { HeadingLevel: > 0 } heading) pageOf.TryAdd(heading, number);
        foreach (var part in fragment.Parts) FindHeadings(part, number, pageOf);
    }

    /// <summary>True if headers and footers are as high with the real number of pages as with the assumed one.</summary>
    private bool HaveSameMargins(int first, int count, List<CountedPage> pages)
    {
        _context.PageCount = count;
        foreach (var (i, page) in pages.Index())
        {
            var (header, footer) = Margins(_sections[page.Section].Template, first + i);
            if (Math.Abs(header.Height + footer.Height - page.MarginHeight) > Space.Tolerance) return false;
        }
        return true;
    }

    /// <summary>Lays out the page that begins at a position. Sections without any content have no page. Returns null if nothing else follows.</summary>
    private LaidOutPage? LayOut(Position position, int number)
    {
        while (true)
        {
            var page = LayOutPage(position, number);
            var isEmptySection = ReferenceEquals(position.Rest, _sections[position.Section].Body) && page.Body.Height <= 0 && page.Next?.Section != position.Section;
            if (!isEmptySection) return page;
            // A document needs at least one page.
            if (page.Next is not { } next) return number == 1 ? page : null;
            position = next;
        }
    }

    private LaidOutPage LayOutPage(Position position, int number)
    {
        var (template, rest) = (_sections[position.Section].Template, position.Rest);
        var (header, footer) = Margins(template, number);
        double top = template.Margins.Top + RoomFor(header, template), room = RoomBetween(header, footer, template);
        var isLargest = !IsNextPageLarger(template, number, room);
        if (room < (isLargest ? MinBodyHeight : 0))
        {
            throw new DocumentException(string.Create(CultureInfo.InvariantCulture,
                $"Page {number} has only {Math.Max(0, room):0.#} points of height for its content. The page is {template.Height:0.#} points high, its margins take {template.Margins.Vertical:0.#}, the header {header.Height:0.#} and the footer {footer.Height:0.#}. Make one of these smaller, or the page larger."));
        }
        _context.WasPageCountUsed = false;
        var (part, later) = rest.Place(new(ContentWidth(template), room, isLargest) { IsAtTop = true }, _context);
        if (isLargest && (part is null || part.Height <= 0 && later is not null))
            throw new DocumentException($"Nothing fits on page {number}, so the document would never end. The problem is near {rest.Description}. Make its content smaller, or the page larger.");
        Position? next = later is not null ? new(position.Section, later) : position.Section + 1 < _sections.Count ? Start(position.Section + 1) : null;
        return new(position.Section, header, footer, part ?? new EmptyFragment(0), top, next, _context.WasPageCountUsed);
    }

    private (Margin Header, Margin Footer) Margins(PageTemplate template, int number)
    {
        _context.PageNumber = number;
        return (PlaceMargin(number == 1 ? template.FirstHeader ?? template.Header : template.Header, template, "header"), PlaceMargin(template.Footer, template, "footer"));
    }

    /// <summary>
    /// Lays out a header or footer. If it shows the number of pages, and nobody knows it yet, it can be drawn later, as long
    /// as its height does not depend on that number. Otherwise the pages have to be counted first.
    /// </summary>
    private Margin PlaceMargin(Block? block, PageTemplate template, string name)
    {
        if (block is null) return default;
        if (_context.PageCount is not null) return new(PlaceWhole(block, template, name), IsLater: false);
        try
        {
            (_context.WasPageCountUsed, _context.PageCount) = (false, LeastPages);
            var least = PlaceWhole(block, template, name);
            if (!_context.WasPageCountUsed) return new(least, IsLater: false);
            _context.PageCount = MostPages;
            Fragment? most;
            // There may be room for the real number, but not for this one.
            try { most = PlaceWhole(block, template, name); }
            catch (DocumentException) { throw new PageCountNeededException(); }
            return Math.Abs((least?.Height ?? 0) - (most?.Height ?? 0)) <= Space.Tolerance ? new(least, IsLater: true) : throw new PageCountNeededException();
        }
        finally { _context.PageCount = null; }
    }

    /// <summary>True for a first page with a header that is higher than those of the other pages. What does not fit there can wait.</summary>
    private bool IsNextPageLarger(PageTemplate template, int number, double room)
    {
        if (number != 1 || template.FirstHeader is null) return false;
        var (header, footer) = Margins(template, number + 1);
        _context.PageNumber = number;
        return RoomBetween(header, footer, template) > room + Space.Tolerance;
    }

    private static double RoomBetween(Margin header, Margin footer, PageTemplate template) =>
        template.Height - template.Margins.Vertical - RoomFor(header, template) - RoomFor(footer, template);

    private static double ContentWidth(PageTemplate template) => template.Width - template.Margins.Horizontal;

    private static double RoomFor(Margin margin, PageTemplate template) => margin.Height > 0 ? margin.Height + template.Gap : 0;

    private Fragment? PlaceWhole(Block? block, PageTemplate template, string name)
    {
        if (block is null) return null;
        var (part, rest) = block.Place(new(ContentWidth(template), template.Height - template.Margins.Vertical, IsFresh: true), _context);
        return rest is null ? part : throw new DocumentException($"The {name} is higher than a whole page. Use less or smaller content in it.");
    }
}
