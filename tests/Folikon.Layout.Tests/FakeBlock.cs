using System.Globalization;
using Folikon.Core.Documents;
using Folikon.Tests.Shared;

namespace Folikon.Layout.Tests;

/// <summary>A block of a known size that writes down where it is drawn.</summary>
internal sealed class FakeBlock(string name, double height, double? step = null, bool staysWithNext = false, double width = 50) : Block
{
    [ThreadStatic]
    private static List<string>? s_drawn;

    /// <summary>How often blocks of this kind were asked to place themselves in this thread.</summary>
    [ThreadStatic]
    private static int s_placements;

    public static int CountPlacements(Action action)
    {
        s_placements = 0;
        action();
        return s_placements;
    }

    public override bool StaysWithNext => staysWithNext;
    public override string Description => $"the fake '{name}'";
    public override WidthNeeds MeasureWidth(LayoutContext context) => new(width / 5, width / 2, width);

    public override Placement Place(Space space, LayoutContext context)
    {
        s_placements++;
        if (space.HasRoomFor(height)) return new(new Fake(name, height), null);
        var placed = step is { } size ? Math.Floor((space.Height + Space.Tolerance) / size) * size : 0;
        if (placed > 0) return new(new Fake(name, placed), new FakeBlock(name, height - placed, step, staysWithNext, width) { SpaceAfter = SpaceAfter });
        return space.IsFresh ? throw new DocumentException($"No room for {Description}.") : new(null, this);
    }

    public override void AddStructure(StructureElement parent) => parent.AddChild(StructureType.Paragraph);

    /// <summary>Lays out a block and says for each page what is where: "a@0+20" is the block a at 0 with a height of 20.</summary>
    public static List<string> PagesOf(Block block, double height, double width = 100)
    {
        var document = new DocumentWriter(new MemoryStream(), SampleDocuments.Properties("Fake", "en"));
        block.AddStructure(document.Root);
        var context = LayoutTest.Context();
        var pages = new List<string>();
        for (var rest = block; rest is not null && pages.Count < 50;)
        {
            var placement = rest.Place(new(width, height, IsFresh: true), context);
            Assert.NotNull(placement.Part);
            Assert.True(placement.Part.Height <= height + Space.Tolerance, $"A part of {placement.Part.Height} is on a page of {height}.");
            pages.Add(Drawn(placement.Part));
            rest = placement.Rest;
        }
        return pages;
    }

    /// <summary>What a part draws, and where.</summary>
    public static string Drawn(Fragment? part)
    {
        if (part is null) return "nothing";
        s_drawn = [];
        part.Draw(new DocumentWriter(new MemoryStream(), SampleDocuments.Properties("Fake", "en")).BeginPage(1000, 1000), 0, 0);
        return string.Join(" ", s_drawn);
    }

    private sealed class Fake(string name, double height) : Fragment
    {
        public override double Height => height;

        public override void Draw(PageCanvas page, double x, double y) =>
            s_drawn!.Add(string.Create(CultureInfo.InvariantCulture, $"{name}@{(x == 0 ? "" : $"{Math.Round(x, 3)},")}{Math.Round(y, 3)}+{Math.Round(height, 3)}"));
    }
}
