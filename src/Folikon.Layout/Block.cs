using Folikon.Core.Documents;
using Folikon.Layout.Text;

namespace Folikon.Layout;

/// <summary>The room for a block, in points.</summary>
/// <param name="Width">The full width.</param>
/// <param name="Height">The height down to the end of the page.</param>
/// <param name="IsFresh">True if nothing is above the block and no later page offers more room, so that waiting would not help.</param>
internal readonly record struct Space(double Width, double Height, bool IsFresh)
{
    /// <summary>True if nothing is above the block on this page. A later page may still offer more room.</summary>
    public bool IsAtTop { get; init; } = IsFresh;

    /// <summary>Sums of many sizes are not exact. Nothing is refused because of less than this.</summary>
    public const double Tolerance = 0.001;

    public bool HasRoomFor(double height) => height <= Height + Tolerance;
}

/// <summary>The answer of a block to the room it was given. At least one of the two parts is not null.</summary>
/// <param name="Part">What fits, or null if nothing does. On a fresh page there always is a part.</param>
/// <param name="Rest">What is left for the next page, or null if everything is placed.</param>
internal readonly record struct Placement(Fragment? Part, Block? Rest);

/// <summary>A laid out piece of a block, ready to be drawn.</summary>
internal abstract class Fragment
{
    public abstract double Height { get; }

    /// <summary>How far the first line of text stands below the top, or null if it does not begin with text.</summary>
    public virtual double? FirstBaseline => null;

    /// <summary>The fragments inside this one, except for those that repeat something from an earlier page.</summary>
    public virtual IEnumerable<Fragment> Parts => [];

    /// <summary>The place that begins here, or null.</summary>
    public virtual Anchor? Anchor => null;

    /// <summary>Draws it with its top left corner at the given place.</summary>
    public abstract void Draw(PageCanvas page, double x, double y);
}

/// <summary>How much width a block can use, in points.</summary>
/// <param name="Least">With less, its content cannot be shown at all.</param>
/// <param name="Comfortable">With this, no word is broken.</param>
/// <param name="Full">With this, nothing has to wrap. More makes no difference.</param>
internal readonly record struct WidthNeeds(double Least, double Comfortable, double Full);

/// <summary>
/// A piece of content, such as a paragraph or a table. A block never changes; what does not fit on
/// one page is returned as another block. Content that can never fit gives a <see cref="DocumentException"/>.
/// </summary>
internal abstract class Block
{
    /// <summary>Space above, unless the block is the first on its page. Between two blocks the larger space counts.</summary>
    public double SpaceBefore { get; init; }

    /// <summary>Space below, unless the block is the last on its page.</summary>
    public double SpaceAfter { get; init; }

    /// <summary>True for headings, which must not stand alone at the end of a page.</summary>
    public virtual bool StaysWithNext => false;

    /// <summary>What this is, for error messages, such as "the image 'logo.png'".</summary>
    public abstract string Description { get; }

    public abstract Placement Place(Space space, LayoutContext context);

    public abstract WidthNeeds MeasureWidth(LayoutContext context);

    /// <summary>
    /// Creates the elements that tell screen readers what this is. Called once for the whole document, in
    /// reading order, before the first page is drawn. Without it, the block is drawn as decoration.
    /// </summary>
    public virtual void AddStructure(StructureElement parent) { }
}
