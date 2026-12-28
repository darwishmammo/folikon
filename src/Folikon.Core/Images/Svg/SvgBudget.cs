namespace Folikon.Core.Images.Svg;

/// <summary>What readers have to draw for a picture.</summary>
/// <param name="Elements">Shapes, texts and images.</param>
/// <param name="Points">Points of shapes, and everything that is about as much work, such as letters, dashes and the colours of gradients.</param>
/// <param name="Pixels">The pixels of images.</param>
internal readonly record struct DrawnWork(long Elements, long Points = 0, long Pixels = 0)
{
    public static DrawnWork operator +(DrawnWork a, DrawnWork b) => new(a.Elements + b.Elements, a.Points + b.Points, a.Pixels + b.Pixels);
    public static DrawnWork operator -(DrawnWork a, DrawnWork b) => new(a.Elements - b.Elements, a.Points - b.Points, a.Pixels - b.Pixels);
}

/// <summary>
/// Counts the work that an SVG file causes, together with all pictures inside it. A file of a few hundred bytes can repeat
/// something a million times, so each repetition counts. The limits keep every file below about 5 seconds and 150 MB that are
/// in use at the same time, and no drawing that people make comes near them. A program can need more for a moment, because
/// .NET only cleans up from time to time; docs/guide/servers.md has those numbers.
/// </summary>
internal sealed class SvgBudget
{
    private const string Advice = "Use a picture with fewer details, or a PNG.";
    private const long MaxCharacters = 10_000_000, MaxValues = 20_000_000, MaxElements = 500_000, MaxRules = 100_000, MaxComparisons = 50_000_000, MaxRead = 50_000_000,
        MaxDrawnElements = 250_000, MaxPoints = 2_000_000, MaxDrawnPixels = 500_000_000, MaxLoadedPixels = 50_000_000;

    private long _characters, _values, _elements, _rules, _comparisons, _read, _loadedPixels;

    /// <summary>Everything that was drawn so far.</summary>
    public DrawnWork Drawn { get; private set; }

    /// <summary>The characters of a file, after unpacking.</summary>
    public void AddCharacters(long count)
    {
        if ((_characters += count) > MaxCharacters) throw new ImageException($"The SVG file has more than 10 million characters, counting the pictures inside it. {Advice}");
    }

    /// <summary>Characters of texts and attributes in the file. Entities can make them much longer than the file itself.</summary>
    public void AddValues(long characters)
    {
        if ((_values += characters) > MaxValues) throw new ImageException($"The SVG file has more than 20 million characters, counting those that come from entities. {Advice}");
    }

    /// <summary>One more element in a file, whether it is drawn or not.</summary>
    public void AddElement()
    {
        if (++_elements > MaxElements) throw new ImageException($"The SVG file has more than 500,000 elements. {Advice}");
    }

    public void AddRule()
    {
        if (++_rules > MaxRules) throw StylesTooComplex();
    }

    /// <summary>Comparing an element with a part of a rule.</summary>
    public void AddComparisons(long count)
    {
        if ((_comparisons += count) > MaxComparisons) throw StylesTooComplex();
    }

    /// <summary>Characters of attributes and styles that are read, each time again.</summary>
    public void AddRead(long characters)
    {
        if ((_read += characters) > MaxRead) throw new ImageException($"The SVG picture repeats something large too often. {Advice}");
    }

    /// <summary>The pixels of an image that has to be unpacked.</summary>
    public void AddLoadedPixels(long count)
    {
        if ((_loadedPixels += count) > MaxLoadedPixels) throw new ImageException("The images inside the SVG picture have more than 50 million pixels together. Make them smaller.");
    }

    /// <summary>Stops a single shape before it fills the memory.</summary>
    public static void CheckPoints(int count)
    {
        if (count > MaxPoints) throw TooManyPoints();
    }

    public void AddPoints(long count) => Add(new(0, count));

    /// <summary>Something that is drawn, each time again.</summary>
    public void Add(DrawnWork work)
    {
        Drawn += work;
        if (Drawn.Elements > MaxDrawnElements) throw new ImageException($"The SVG picture draws more than 250,000 elements, counting those that are repeated. {Advice}");
        if (Drawn.Points > MaxPoints) throw TooManyPoints();
        if (Drawn.Pixels > MaxDrawnPixels) throw new ImageException($"The SVG picture draws images with more than 500 million pixels, counting those that are repeated. {Advice}");
    }

    private static ImageException TooManyPoints() => new($"The SVG picture has more than 2 million points and letters, counting those that are repeated. {Advice}");

    private static ImageException StylesTooComplex() => new("The style sheets of the SVG file are too complex. Save the picture without unused styles, or as PNG.");
}
