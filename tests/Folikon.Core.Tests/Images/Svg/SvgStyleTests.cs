using static Folikon.Core.Tests.Images.Svg.SvgTest;

namespace Folikon.Core.Tests.Images.Svg;

public class SvgStyleTests
{
    private const string Red = "#FF0000", Green = "#008000", Blue = "#0000FF", Black = "#000000";

    [Theory]
    [InlineData("rect{fill:red}", Red)]
    [InlineData(".a{fill:red}", Red)]
    [InlineData("#r{fill:red}", Red)]
    [InlineData("*{fill:red}", Red)]
    [InlineData("rect.a#r{fill:red}", Red)]
    [InlineData(".b.a{fill:red}", Red)]
    [InlineData("circle,.a , .x{fill:red}", Red)]
    [InlineData("svg rect{fill:red}", Red)]
    [InlineData("g>rect{fill:red}", Red)]
    [InlineData("svg > g > rect{fill:red}", Red)]
    [InlineData("svg g rect{fill:red}", Red)]
    [InlineData("#outer .a{fill:red}", Red)]
    [InlineData("svg>rect{fill:red}", Black)]
    [InlineData("rect g{fill:red}", Black)]
    [InlineData(".c{fill:red}", Black)]
    [InlineData("circle{fill:red}", Black)]
    [InlineData("Rect{fill:red}", Black)]
    // The more specific rule wins, then the later one.
    [InlineData("#r{fill:red}.a.b{fill:blue}rect{fill:green}", Red)]
    [InlineData(".a{fill:red}rect{fill:blue}", Red)]
    [InlineData("g .a{fill:red}.a{fill:blue}", Red)]
    [InlineData(".a{fill:blue}.b{fill:red}", Red)]
    [InlineData("rect{fill:red!important}#r{fill:blue}", Red)]
    [InlineData("rect{fill:red ! important}#r{fill:blue !important}", Blue)]
    // Everything that is not a rule is left out.
    [InlineData("/* .a{fill:blue} */ .a{/**/fill:red;}", Red)]
    [InlineData("<!-- .a{fill:red} -->", Red)]
    [InlineData("@import url(x.css); .a{fill:red}", Red)]
    [InlineData("@media print{.a{fill:blue}.b{fill:blue}} .a{fill:red}", Red)]
    [InlineData("@font-face{font-family:x;src:url(data:font/woff;base64,AAAA)}.a{fill:red}", Red)]
    [InlineData(".a{color:;;fill:red;stroke}", Red)]
    [InlineData(".a{fill:red", Red)]
    [InlineData(".a{fill:redd}", Black)]
    [InlineData("", Black)]
    public void Rules_apply_by_their_rank(string sheet, string expected) =>
        Assert.Equal(expected, Colors(Picture($"<style>{sheet.Replace("<!--", "<![CDATA[<!--").Replace("-->", "-->]]>").Replace(">rect", "&gt;rect").Replace("g > ", "g &gt; ").Replace("svg > ", "svg &gt; ")}</style><g id='outer'><rect id='r' class='a b' width='9' height='9'/></g>")));

    [Fact]
    public void Own_styles_come_before_sheets_and_sheets_before_attributes()
    {
        const string sheet = "<style>.a{fill:blue}.i{fill:green !important}</style>";
        Assert.Equal(Blue, Colors(Picture($"{sheet}<rect class='a' fill='red' width='9' height='9'/>")));
        Assert.Equal(Red, Colors(Picture($"{sheet}<rect class='a' style='fill:red' width='9' height='9'/>")));
        Assert.Equal(Green, Colors(Picture($"{sheet}<rect class='i' style='fill:red' width='9' height='9'/>")));
        Assert.Equal(Red, Colors(Picture($"{sheet}<rect class='i' style='fill:red!important' width='9' height='9'/>")));
        // A sheet counts for the whole file, also for what comes before it.
        Assert.Equal(Blue, Colors(Picture($"<rect class='a' width='9' height='9'/>{sheet}")));
    }

    [Fact]
    public void Elements_inherit_from_those_around_them()
    {
        Assert.Equal(Red, Colors(Picture("<g fill='red'><g><rect width='9' height='9'/></g></g>")));
        Assert.Equal(Red, Colors(Picture("<g fill='red'><rect fill='inherit' width='9' height='9'/></g>")));
        // It is the colour of the element itself, not of the one that says "currentColor".
        Assert.Equal(Red, Colors(Picture("<g fill='currentColor' color='blue'><rect color='red' width='9' height='9'/></g>")));
        // An element that is shown by another one belongs to that place, but rules see where it stands in the file.
        Assert.Equal($"{Red} {Blue}", Colors(Picture("<style>.x rect{fill:blue}</style><defs><rect id='a' width='9' height='9'/><g class='x'><rect id='b' width='9' height='9'/></g></defs><g fill='red'><use href='#a'/><use xlink:href='#b'/></g>")));
        // Opacity is not inherited, but "inherit" takes it from the parent.
        var steps = All(Picture("<g opacity='0.5'><rect width='9' height='9'/><rect opacity='inherit' width='9' height='9'/></g>").Steps).ToList();
        Assert.Equal([0.5], steps.OfType<Core.Drawing.DrawingStep.Group>().Select(g => g.Opacity));
        Assert.Equal([1, 0.5], steps.OfType<Core.Drawing.DrawingStep.Fill>().Select(f => ((Core.Drawing.Paint.Solid)f.Paint).Opacity));
    }

    [Fact]
    public void Selectors_that_are_not_understood_give_a_warning()
    {
        var reported = new List<Diagnostic>();
        Assert.Equal(Red, Colors(Picture("<style>rect:hover{fill:blue} [x], .a{fill:red} rect + rect{fill:blue} rect:hover{stroke:blue}</style><rect class='a' x='1' width='9' height='9'/>", reported)));
        Assert.Equal(["FOL011", "FOL011", "FOL011"], reported.Select(r => r.Code));
        Assert.All(["'rect:hover'", "'[x]'", "'rect + rect'"], s => Assert.Contains(reported, r => r.Message.Contains(s, StringComparison.Ordinal)));
    }

    /// <summary>Browsers know more kinds of colours, and websites define names for them. In black, a chart would be wrong without anybody noticing.</summary>
    [Fact]
    public void Colours_that_are_not_understood_give_a_warning()
    {
        foreach (var (attributes, value) in new[]
        {
            ("fill='var(--chart-1)'", "fill: var(--chart-1)"), ("fill='oklch(0.65 0.2 40)'", "fill: oklch(0.65 0.2 40)"), ("style='--c:#0a0;fill:var(--c)'", "fill: var(--c)"), ("fill='context-fill'", "fill: context-fill"),
            ("class='a'", "stroke: lab(50% 40 60)"), ("fill='url(#g)'", "stop-color: oklch(0.6 0.1 20)"), ("stroke-width='var(--w)'", "stroke-width: var(--w)"), ("font='1px x' style='color:oklch(1 0 0)'", "color: oklch(1 0 0)"),
        })
        {
            var reported = Reported(attributes);
            Assert.Equal("FOL010", Assert.Single(reported).Code);
            Assert.Contains($"'{value}'", reported[0].Message);
        }

        // Where something else is understood, nobody has to know. The same is true if the element asks for the colour around it.
        Assert.All(["fill='#0a0' style='fill:oklch(0.65 0.2 40)'", "style='fill:red;fill:oklch(0.65 0.2 40)'", "class='b' fill='oklch(0.65 0.2 40)'", "fill='var(--a, red)'", "fill=''", "fill='inherit'", "style='fill:unset'", "font-family='var(--font)'", "style='cursor:var(--x)'"],
            a => Assert.Empty(Reported(a)));

        // Thousands of warnings help nobody.
        var many = new List<Diagnostic>();
        Picture(string.Concat(Enumerable.Range(0, 500).Select(i => $"<rect width='9' height='9' fill='c{i}'/>")), many);
        Assert.Equal(21, many.Count);
        Assert.Contains("not listed", many[^1].Message);

        static List<Diagnostic> Reported(string attributes)
        {
            var reported = new List<Diagnostic>();
            Picture($"<style>.a{{stroke:lab(50% 40 60)}} .b{{fill:red}}</style><linearGradient id='g'><stop stop-color='oklch(0.6 0.1 20)'/></linearGradient><rect {attributes} width='9' height='9'/>", reported);
            return reported;
        }
    }

    /// <summary>Comparing each part with every element around would take longer than anybody can wait.</summary>
    [Fact]
    public void Long_selectors_in_deep_files_are_fast()
    {
        var selector = string.Join(" ", Enumerable.Repeat("g", 200));
        var content = string.Concat(Enumerable.Repeat("<g>", 500)) + "<rect width='9' height='9'/>" + string.Concat(Enumerable.Repeat("</g>", 500));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal(Red, Colors(Picture($"<style>.x {selector} rect{{fill:blue}} {selector} rect{{fill:red}}</style>{content}")));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"Took {clock.Elapsed}.");
    }
}
