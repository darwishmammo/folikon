using Folikon.Core.Drawing;
using Folikon.Core.Files;
using Folikon.Core.Fonts;
using Folikon.Core.Images;
using Folikon.Core.Objects;

namespace Folikon.Core.Documents;

/// <summary>
/// Writes a tagged document that conforms to PDF/A-3a and PDF/UA-1. Pages can be sent to the
/// stream as soon as they are finished, so long documents do not have to fit in memory.
/// </summary>
internal sealed class DocumentWriter
{
    /// <summary>How much of the end of a document is collected before it is sent. For long tables the structure alone has many megabytes.</summary>
    private const int MaxWaitingAtEnd = 256 * 1024;

    /// <summary>The limits of the PDF standard, in points.</summary>
    public const double MinPageSize = 3, MaxPageSize = 14400;


    /// <summary>The order that readers expect in lists of names.</summary>
    private static readonly Comparer<byte[]> s_byBytes = Comparer<byte[]>.Create((a, b) => a.AsSpan().SequenceCompareTo(b));

    private readonly Stream _stream;
    private readonly DocumentProperties _properties;
    private readonly PdfOutput _output = new();

    /// <summary>What is on the current page, and in a place that is drawn later. The memory is used again for the next one.</summary>
    private readonly PdfOutput _content = new(), _laterContent = new();

    /// <summary>The places that are not drawn yet.</summary>
    private readonly HashSet<LaterDrawing> _waiting = [];
    private readonly PdfFileWriter _file;
    private readonly PdfReference _pageTree;
    private readonly List<PdfReference> _pages = [];
    /// <summary>
    /// What leads from the content of a page to its elements, or from the area of a link to its element. Each gets the next
    /// number when the page is finished, because pages are sent before the number of pages is known.
    /// </summary>
    private readonly List<PdfReference> _owners = [];
    private readonly Dictionary<FontFace, (string Name, EmbeddedFont Font)> _fonts = [];
    private readonly Dictionary<string, (int Page, double Y)> _destinations = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _usedDestinations = new(StringComparer.Ordinal);
    private readonly EmbeddedImages _images;
    private readonly EmbeddedPictures _pictures;
    private PageCanvas? _page;
    private IReadOnlyList<OutlineEntry> _outline = [];
    private bool _finished, _isOutlineOpen;

    /// <summary>The stream only has to accept data. It is never asked for its position and stays open.</summary>
    public DocumentWriter(Stream stream, DocumentProperties properties)
    {
        properties.Validate();
        _stream = stream;
        _properties = properties;
        _file = new PdfFileWriter(_output);
        _pageTree = _file.Reserve();
        _images = new EmbeddedImages(_file);
        _pictures = new EmbeddedPictures(_file, _images, FindFont);
        Root = StructureElement.NewDocument(properties.Language!);
    }

    /// <summary>The element that all headings and paragraphs belong to.</summary>
    public StructureElement Root { get; }

    /// <summary>The number of pages so far.</summary>
    public int PageCount => _pages.Count + (_page is null ? 0 : 1);

    /// <summary>Bytes waiting to be sent to the stream.</summary>
    internal int BufferedBytes => _output.BufferedBytes;

    /// <summary>Starts a page and finishes the one before it. Sizes are in points; A4 is 595.28 by 841.89.</summary>
    public PageCanvas BeginPage(double width, double height)
    {
        CheckNotFinished();
        CheckSize(width, nameof(width));
        CheckSize(height, nameof(height));
        EndPage();
        return _page = new PageCanvas(this, _content, _pages.Count, width, height);
    }

    /// <summary>Sets the bookmarks. This is possible until the document is finished.</summary>
    /// <param name="entries">The bookmarks in the order of the document.</param>
    /// <param name="isOpen">True if readers show them at once.</param>
    public void SetOutline(IReadOnlyList<OutlineEntry> entries, bool isOpen)
    {
        CheckNotFinished();
        foreach (var entry in entries) PdfString.CheckSize(entry.Title, "title of a bookmark");
        (_outline, _isOutlineOpen) = (entries, isOpen);
    }

    /// <summary>Draws decoration into a place of any page. This is possible once for each place, until the document is finished.</summary>
    public void Draw(LaterDrawing place, Action<PageCanvas> draw)
    {
        CheckNotFinished();
        if (!_waiting.Remove(place)) throw new InvalidOperationException($"The place on page {place.PageIndex + 1} is already drawn, or it belongs to another document.");
        _laterContent.Clear();
        var canvas = new PageCanvas(this, _laterContent, place.PageIndex, place.Width, place.Height, isLater: true) { Decoration = place.Kind };
        draw(canvas);
        canvas.IsFinished = true;
        var form = new PdfDictionary
        {
            ["Type"] = new PdfName("XObject"),
            ["Subtype"] = new PdfName("Form"),
            ["BBox"] = new PdfArray(new PdfInteger(0), new PdfInteger(0), new PdfReal(place.Width), new PdfReal(place.Height)),
            ["Resources"] = ResourcesOf(canvas),
        };
        if (canvas.HasTransparency) form["Group"] = PictureForm.TransparencyGroup();
        _file.WriteCompressed(place.Reference, form, _laterContent.Written);
    }

    internal void AddLater(LaterDrawing place) => _waiting.Add(place);

    internal PdfReference ReserveObject() => _file.Reserve();

    internal (string Name, PdfReference Reference) FindImage(RasterImage image) => _images.Find(image);

    internal EmbeddedPicture FindPicture(VectorPicture picture, IPictureFonts fonts, Matrix place) => _pictures.Find(picture, fonts, place);

    internal void AddDestination(string name, int page, double y)
    {
        PdfString.CheckSize(name, "name of a place");
        if (!_destinations.TryAdd(name, (page, y)))
            throw new DocumentException($"Two places have the name '{name}': one on page {_destinations[name].Page + 1} and one on page {page + 1}. Links would not know where to go, so give each a name of its own.");
    }

    internal void UseDestination(string name, int page) => _usedDestinations.TryAdd(name, page);

    /// <summary>Sends all finished pages to the stream. The current page can still be drawn on.</summary>
    public void Flush() => _output.FlushTo(_stream);

    /// <inheritdoc cref="Flush"/>
    public Task FlushAsync(CancellationToken ct) => _output.FlushToAsync(_stream, ct);

    /// <summary>Completes the document. The stream stays open.</summary>
    public void Finish()
    {
        foreach (var _ in WriteEnd()) Flush();
        Flush();
    }

    /// <inheritdoc cref="Finish"/>
    public async Task FinishAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        foreach (var _ in WriteEnd()) await FlushAsync(ct).ConfigureAwait(false);
        await FlushAsync(ct).ConfigureAwait(false);
    }

    private void CheckNotFinished()
    {
        if (_finished) throw new InvalidOperationException("The document is already finished. Create a new one for more pages.");
    }

    private static void CheckSize(double size, string name)
    {
        if (!(size >= MinPageSize && size <= MaxPageSize))
            throw new ArgumentOutOfRangeException(name, size, $"A page side must be at least {MinPageSize} points (1 millimetre) and at most {MaxPageSize} points (5 metres).");
    }

    internal (string Name, EmbeddedFont Font) FindFont(FontFace face)
    {
        if (!_fonts.TryGetValue(face, out var font))
            _fonts[face] = font = ($"F{_fonts.Count + 1}", new EmbeddedFont(face, _file));
        return font;
    }

    private void EndPage()
    {
        if (_page is not { } canvas) return;
        canvas.IsFinished = true;
        // Without any content, it can still turn out that everything around an element is left out.
        var closed = Root.TakeClosed().Where(e => !e.IsEmpty).ToList();
        foreach (var element in closed) NumberInReadingOrder(element);

        var page = new PdfDictionary
        {
            ["Type"] = new PdfName("Page"),
            ["Parent"] = _pageTree,
            ["MediaBox"] = new PdfArray(new PdfInteger(0), new PdfInteger(0), new PdfReal(canvas.Width), new PdfReal(canvas.Height)),
            ["Resources"] = ResourcesOf(canvas),
            ["Contents"] = _file.AddCompressed(new PdfDictionary(), _content.Written),
        };
        _content.Clear();
        // Says in which colours transparent parts are mixed.
        if (canvas.HasTransparency) page["Group"] = PictureForm.TransparencyGroup();
        if (canvas.ContentOwners.Count > 0) page["StructParents"] = NextKey(_file.Add(new PdfArray(canvas.ContentOwners.Select(ReferenceOf))));
        if (canvas.Links.Count > 0)
        {
            foreach (var (reference, element, annotation) in canvas.Links)
            {
                annotation["StructParent"] = NextKey(ReferenceOf(element));
                _file.Write(reference, annotation);
            }
            page["Annots"] = new PdfArray(canvas.Links.Select(l => l.Reference));
            // The tab key goes through the links in the order in which they are read.
            page["Tabs"] = new PdfName("S");
        }
        _pages.Add(_file.Add(page));
        _page = null;

        foreach (var element in closed)
        {
            foreach (var part in WithAllInside(element)) WriteElement(part);
            element.Parent!.Forget(element);
        }

        PdfInteger NextKey(PdfReference owner)
        {
            _owners.Add(owner);
            return new(_owners.Count - 1);
        }
    }

    private PdfReference ReferenceOf(StructureElement element) => element.Reference ??= _file.Reserve();

    /// <summary>Numbers that follow each other can be compressed better.</summary>
    private void NumberInReadingOrder(StructureElement start)
    {
        foreach (var element in WithAllInside(start)) ReferenceOf(element);
    }

    private static PdfDictionary ResourcesOf(PageCanvas canvas)
    {
        var fonts = new PdfDictionary();
        foreach (var (name, reference) in canvas.Fonts) fonts[name] = reference;
        var resources = new PdfDictionary { ["Font"] = fonts };
        if (canvas.Images.Count == 0) return resources;
        var images = new PdfDictionary();
        foreach (var (name, reference) in canvas.Images) images[name] = reference;
        resources["XObject"] = images;
        return resources;
    }

    /// <summary>Writes everything after the pages. Returns now and then, so that the caller can send what is ready.</summary>
    private IEnumerable<int> WriteEnd()
    {
        CheckNotFinished();
        EndPage();
        if (_pages.Count == 0) throw new DocumentException("The document has no pages. Add some content before saving it.");
        if (_waiting.Count > 0) throw new InvalidOperationException($"A place on page {_waiting.Min(p => p.PageIndex) + 1} was reserved, but nothing was drawn there.");
        Root.Check();
        CheckDestinations();
        _finished = true;

        _file.Write(_pageTree, new PdfDictionary
        {
            ["Type"] = new PdfName("Pages"),
            ["Kids"] = new PdfArray(_pages),
            ["Count"] = new PdfInteger(_pages.Count),
        });
        foreach (var (_, font) in _fonts.Values) font.Finish();
        yield return _output.BufferedBytes;
        var structure = _file.Reserve();
        foreach (var waiting in WriteStructure(structure)) yield return waiting;

        var catalog = new PdfDictionary
        {
            ["Type"] = new PdfName("Catalog"),
            ["Pages"] = _pageTree,
            ["Lang"] = PdfString.FromText(_properties.Language!),
            ["MarkInfo"] = new PdfDictionary { ["Marked"] = new PdfBoolean(true) },
            ["ViewerPreferences"] = new PdfDictionary { ["DisplayDocTitle"] = new PdfBoolean(true) },
            ["StructTreeRoot"] = structure,
            ["Metadata"] = _file.Add(new PdfStream(new PdfDictionary { ["Type"] = new PdfName("Metadata"), ["Subtype"] = new PdfName("XML") },
                XmpMetadata.BuildXmp(_properties))),
            ["OutputIntents"] = new PdfArray(WriteOutputIntent()),
        };
        var names = new PdfDictionary();
        if (_destinations.Count > 0) names["Dests"] = WriteDestinations();
        if (_properties.Files.Count > 0) AddFiles(catalog, names);
        if (names.Count > 0) catalog["Names"] = names;
        if (_outline.Count > 0)
        {
            catalog["Outlines"] = Outline.Write(_file, _outline);
            if (_isOutlineOpen) catalog["PageMode"] = new PdfName("UseOutlines");
        }
        _file.Finish(_file.Add(catalog), _file.Add(XmpMetadata.BuildInfo(_properties)));
    }

    /// <summary>No validator notices a link that leads nowhere.</summary>
    private void CheckDestinations()
    {
        foreach (var (name, page) in _usedDestinations)
            if (!_destinations.ContainsKey(name)) throw Missing($"A link on page {page + 1}", name);
        foreach (var entry in _outline)
            if (!_destinations.ContainsKey(entry.Destination)) throw Missing($"The bookmark '{entry.Title}'", entry.Destination);

        static DocumentException Missing(string what, string name) =>
            new($"{what} leads to '{name}', but no place in the document has this name. Capital letters make a difference. Correct the name, or give it to the place.");
    }

    private PdfReference WriteDestinations()
    {
        PdfArray names = [];
        foreach (var (name, (page, y)) in _destinations.OrderBy(d => PdfString.BytesOf(d.Key), s_byBytes))
        {
            names.Add(PdfString.FromText(name));
            // Readers keep the distance from the left and the zoom.
            names.Add(new PdfArray(_pages[page], new PdfName("XYZ"), PdfNull.Instance, new PdfReal(y), PdfNull.Instance));
        }
        return _file.Add(new PdfDictionary { ["Names"] = names });
    }

    /// <summary>
    /// Adds the attachments. The catalog mentions each of them twice: as belonging to the document, which PDF/A
    /// asks for, and by name, which is where most programs look.
    /// </summary>
    private void AddFiles(PdfDictionary catalog, PdfDictionary allNames)
    {
        var date = XmpMetadata.BuildInfo(_properties)["ModDate"];
        PdfArray associated = [], names = [];
        foreach (var file in _properties.Files.OrderBy(f => PdfString.BytesOf(f.Name), s_byBytes))
        {
            var content = _file.AddCompressed(new PdfDictionary
            {
                ["Type"] = new PdfName("EmbeddedFile"),
                ["Subtype"] = new PdfName(file.MediaType),
                ["Params"] = new PdfDictionary { ["Size"] = new PdfInteger(file.Content.Length), ["ModDate"] = date },
            }, file.Content);
            var name = PdfString.FromText(file.Name);
            var specification = _file.Add(new PdfDictionary
            {
                ["Type"] = new PdfName("Filespec"),
                ["F"] = name,
                ["UF"] = name,
                ["Desc"] = PdfString.FromText(file.Description),
                ["AFRelationship"] = new PdfName(file.Relationship),
                ["EF"] = new PdfDictionary { ["F"] = content, ["UF"] = content },
            });
            associated.Add(specification);
            names.Add(name);
            names.Add(specification);
        }
        catalog["AF"] = associated;
        allNames["EmbeddedFiles"] = new PdfDictionary { ["Names"] = names };
    }

    /// <summary>Says which kind of RGB the colours are, so that they look the same everywhere.</summary>
    private PdfReference WriteOutputIntent() => _file.Add(new PdfDictionary
    {
        ["Type"] = new PdfName("OutputIntent"),
        ["S"] = new PdfName("GTS_PDFA1"),
        ["OutputConditionIdentifier"] = PdfString.FromText("sRGB"),
        ["Info"] = PdfString.FromText("sRGB IEC61966-2.1"),
        ["DestOutputProfile"] = _file.AddCompressed(new PdfDictionary { ["N"] = new PdfInteger(3) }, Resources.Read("sRGB-v2-magic.icc")),
    });

    private IEnumerable<int> WriteStructure(PdfReference root)
    {
        NumberInReadingOrder(Root);
        foreach (var element in WithAllInside(Root))
        {
            WriteElement(element, root);
            if (_output.BufferedBytes > MaxWaitingAtEnd) yield return _output.BufferedBytes;
        }

        var parents = new PdfArray();
        foreach (var (key, owner) in _owners.Index())
        {
            parents.Add(new PdfInteger(key));
            parents.Add(owner);
        }
        _file.Write(root, new PdfDictionary
        {
            ["Type"] = new PdfName("StructTreeRoot"),
            ["K"] = ReferenceOf(Root),
            ["ParentTree"] = _file.Add(new PdfDictionary { ["Nums"] = parents }),
            ["ParentTreeNextKey"] = new PdfInteger(_owners.Count),
        });
    }

    /// <summary>An element and all elements inside it that belong into the file and are not there yet.</summary>
    private static IEnumerable<StructureElement> WithAllInside(StructureElement start)
    {
        var next = new Stack<StructureElement>([start]);
        while (next.TryPop(out var element))
        {
            yield return element;
            for (var i = element.Items.Count - 1; i >= 0; i--)
                if (element.Items[i].Child is { IsLeftOut: false } child) next.Push(child);
        }
    }

    /// <param name="element">The element. Those inside it are written on their own.</param>
    /// <param name="root">What the outermost element belongs to.</param>
    private void WriteElement(StructureElement element, PdfReference? root = null)
    {
        int? firstPage = null;
        foreach (var item in element.Items)
        {
            if (item.Child is not null || item.Written is not null) continue;
            firstPage = item.Page;
            break;
        }
        var content = new PdfArray();
        foreach (var item in element.Items)
        {
            if (item.Child is { } child)
            {
                if (!child.IsLeftOut) content.Add(ReferenceOf(child));
            }
            else if (item.Written is { } written) content.Add(written);
            else if (item.Annotation is { } annotation)
            {
                content.Add(new PdfDictionary { ["Type"] = new PdfName("OBJR"), ["Pg"] = _pages[item.Page], ["Obj"] = annotation });
            }
            else if (item.Page == firstPage) content.Add(new PdfInteger(item.ContentId));
            else
            {
                content.Add(new PdfDictionary
                {
                    ["Type"] = new PdfName("MCR"),
                    ["Pg"] = _pages[item.Page],
                    ["MCID"] = new PdfInteger(item.ContentId),
                });
            }
        }
        var dictionary = new PdfDictionary
        {
            ["Type"] = new PdfName("StructElem"),
            ["S"] = new PdfName(element.Tag),
            ["P"] = element.Parent is { } parent ? ReferenceOf(parent) : root!,
        };
        if (firstPage is { } page) dictionary["Pg"] = _pages[page];
        if (content.Count > 0) dictionary["K"] = content;
        if (element.Attributes() is { } attributes) dictionary["A"] = attributes;
        if (element.Language is { } language) dictionary["Lang"] = PdfString.FromText(language);
        if (element.Description is { } description) dictionary["Alt"] = PdfString.FromText(description);
        _file.Write(ReferenceOf(element), dictionary);
    }
}
