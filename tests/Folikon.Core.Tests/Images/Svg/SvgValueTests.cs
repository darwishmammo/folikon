using Folikon.Core.Drawing;
using Folikon.Core.Images.Svg;
using static Folikon.Core.Tests.Images.Svg.SvgTest;

namespace Folikon.Core.Tests.Images.Svg;

public class SvgValueTests
{
    [Theory]
    [InlineData("M10-20.5.5", "M10 -20.5")]
    [InlineData("M10-20.5.5.5", "M10 -20.5 L0.5 0.5")]
    [InlineData("m10 10 5 5 5-5", "M10 10 L15 15 L20 10")]
    [InlineData("M1,2,3,4", "M1 2 L3 4")]
    [InlineData("M0 0h10v10H5V2z", "M0 0 L10 0 L10 10 L5 10 L5 2 Z")]
    [InlineData("M10 10h5v5zl2 3", "M10 10 L15 10 L15 15 Z M10 10 L12 13")]
    [InlineData("M10 10h5zm1 1h1", "M10 10 L15 10 Z M11 11 L12 11")]
    [InlineData("M0 0 M5 5 L6 6", "M5 5 L6 6")]
    [InlineData("M0 0C1 1 2 1 3 0S5-1 6 0", "M0 0 C1 1 2 1 3 0 C4 -1 5 -1 6 0")]
    [InlineData("M0 0S1 1 3 0", "M0 0 C0 0 1 1 3 0")]
    [InlineData("M0 0q3 3 6 0t6 0", "M0 0 C2 2 4 2 6 0 C8 -2 10 -2 12 0")]
    [InlineData("M0 0a5 5 0 0110 0", "M0 0 C0 -2.8 2.2 -5 5 -5 C7.8 -5 10 -2.8 10 0")]
    [InlineData("M0 0a5 5 0 0 0 10 0", "M0 0 C0 2.8 2.2 5 5 5 C7.8 5 10 2.8 10 0")]
    [InlineData("M0 0a1 1 0 01.5.5", "M0 0 C0.3 0 0.5 0.2 0.5 0.5", 1)]
    [InlineData("M0 0A0 5 0 0 1 9 9", "M0 0 L9 9")]
    [InlineData("M0 0A2 2 0 0 1 0 0L1 1", "M0 0 L1 1")]
    [InlineData("M1e1 1E+1 l-1e-1 0", "M10 10 L9.9 10")]
    [InlineData("M0 0 L5", "M0 0")]
    [InlineData("M0 0 L5 5 x 7 7", "M0 0 L5 5")]
    [InlineData("M0 0 L5 5 z 7 7", "M0 0 L5 5 Z")]
    [InlineData("M0 0 a1 1 0 2 0 5 5", "M0 0")]
    [InlineData("L5 5", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    [InlineData("M0 0 L1e999 5 L6 6", "M0 0")]
    public void Path_data_is_read_up_to_the_first_mistake(string? data, string expected, int roughness = 0)
    {
        var actual = Show(SvgPath.Read(data));
        // Small arcs only have to end in the right place.
        if (roughness > 0) Assert.Equal(expected[^7..], actual[^7..]);
        else Assert.Equal(expected, actual);
    }

    [Fact]
    public void Arcs_are_circles_everywhere()
    {
        foreach (var (rotation, large, clockwise) in new[] { (0, 0, 0), (0, 0, 1), (0, 1, 0), (0, 1, 1), (30, 1, 1), (-75, 0, 1) })
        {
            var path = SvgPath.Read($"M20 30 A25 25 {rotation} {large} {clockwise} 40 50");
            // The centre is 25 away from both ends, on one side or the other.
            var half = Math.Sqrt(200);
            var distance = Math.Sqrt(25 * 25 - half * half) / half * 10;
            var side = large == clockwise ? 1 : -1;
            var center = new Point(30 + side * distance, 40 - side * distance);
            var points = path.Points;
            Assert.All(Enumerable.Range(0, points.Count / 3), i =>
            {
                Point a = points[3 * i], b = points[3 * i + 1], c = points[3 * i + 2], d = points[3 * i + 3];
                foreach (var t in new[] { 0, 0.25, 0.5, 0.8, 1 })
                {
                    double s = 1 - t, x = s * s * s * a.X + 3 * s * s * t * b.X + 3 * s * t * t * c.X + t * t * t * d.X, y = s * s * s * a.Y + 3 * s * s * t * b.Y + 3 * s * t * t * c.Y + t * t * t * d.Y;
                    Assert.Equal(25, Math.Sqrt((x - center.X) * (x - center.X) + (y - center.Y) * (y - center.Y)), 0.01);
                }
            });
            Assert.Equal((40, 50), (points[^1].X, points[^1].Y));
        }
    }

    [Theory]
    [InlineData("10", 10), InlineData(" 10px ", 10), InlineData("72pt", 96), InlineData("6pc", 96), InlineData("1in", 96), InlineData("2.54cm", 96), InlineData("25.4mm", 96), InlineData("101.6Q", 96)]
    [InlineData("1em", 16), InlineData("2ex", 16), InlineData("1rem", 16), InlineData("10%", 20), InlineData("10vw", 20), InlineData("10vh", 10), InlineData("10vmin", 10), InlineData("10vmax", 20), InlineData("1E1", 10), InlineData("-.5e1PX", -5)]
    [InlineData("", 0), InlineData("10 px", 0), InlineData("10abc", 0), InlineData("NaN", 0), InlineData("1e400", 0), InlineData("ten", 0)]
    public void Lengths_can_have_all_units(string length, double x)
    {
        var picture = Load($"<svg viewBox='0 0 200 100' xmlns='http://www.w3.org/2000/svg'><rect x='{length}' width='5' height='5'/></svg>");
        Assert.Equal(x, ((DrawingStep.Fill)Assert.Single(picture.Steps)).Path.Points[0].X, 1e-9);
    }

    [Theory]
    [InlineData("#f80", "#FF8800"), InlineData("#F80C", "#FF8800", 0.8), InlineData("#ff8800", "#FF8800"), InlineData("#ff880080", "#FF8800", 0.50196)]
    [InlineData("rgb(255,136,0)", "#FF8800"), InlineData("RGB( 255 , 136 , 0 )", "#FF8800"), InlineData("rgb(100%,50%,0%)", "#FF8000"), InlineData("rgb(300, -5, 0)", "#FF0000"), InlineData("rgb(127.6, 0, 0)", "#800000")]
    [InlineData("rgba(255,136,0,.5)", "#FF8800", 0.5), InlineData("rgb(255 136 0 / 50%)", "#FF8800", 0.5), InlineData("rgba(1,2,3,7)", "#010203")]
    [InlineData("hsl(120,100%,25%)", "#008000"), InlineData("hsla(480deg 100% 25% / 0.5)", "#008000", 0.5), InlineData("hsl(-240, 200%, 25%)", "#008000"), InlineData("hsl(0,0%,100%)", "#FFFFFF")]
    [InlineData("rebeccapurple", "#663399"), InlineData("LightGoldenrodYellow", "#FAFAD2"), InlineData(" grey ", "#808080"), InlineData("transparent", "#000000", 0)]
    public void Colours_can_be_written_in_many_ways(string text, string expected, double opacity = 1)
    {
        var (color, actual) = SvgValues.Color(text)!.Value;
        Assert.Equal((expected, opacity), (Hex(color), Math.Round(actual, 5)));
    }

    [Theory, InlineData(""), InlineData("#12"), InlineData("#12345"), InlineData("#ggg"), InlineData("rgb(1,2)"), InlineData("rgb(1,2,3,4,5)"), InlineData("rgb(1,,2,3)"), InlineData("rgb(1,2,3"), InlineData("lab(1 2 3)"), InlineData("redd"), InlineData("#+12")]
    public void Other_colours_are_ignored(string text) => Assert.Null(SvgValues.Color(text));

    [Fact]
    public void All_colour_names_are_known()
    {
        // The names of .NET have no "grey" and no "rebeccapurple", but otherwise come from the same list.
        var names = typeof(System.Drawing.Color).GetProperties().Where(p => p.PropertyType == typeof(System.Drawing.Color)).Select(p => (System.Drawing.Color)p.GetValue(null)!).Where(c => c.A == 255).ToList();
        Assert.True(names.Count >= 140);
        foreach (var color in names.Where(c => c.Name != "RebeccaPurple"))
        {
            Assert.Equal((color.R, color.G, color.B), SvgValues.Color(color.Name) is var (c, _) ? (c.R, c.G, c.B) : default);
            if (color.Name.Contains("Gray", StringComparison.Ordinal)) Assert.Equal(SvgValues.Color(color.Name), SvgValues.Color(color.Name.Replace("Gray", "Grey", StringComparison.Ordinal)));
        }
    }

    [Theory]
    [InlineData("translate(10)", 11, 1), InlineData("translate(10,20)", 11, 21), InlineData("scale(2)", 2, 2), InlineData("scale(2 3)", 2, 3), InlineData("rotate(90)", -1, 1), InlineData("rotate(90 1 1)", 1, 1)]
    [InlineData("matrix(1 0 0 1 5 6)", 6, 7), InlineData("skewX(45)", 2, 1), InlineData("skewY(45)", 1, 2), InlineData(" translate(1 , 1) , scale( 3 )", 4, 4), InlineData("scale(3)translate(1,1)", 6, 6)]
    [InlineData("rotate(0.25turn)", -1, 1), InlineData("translate(3px, 4px)", 4, 5), InlineData("none", 1, 1), InlineData("", 1, 1)]
    public void Transformations_are_applied_from_the_last_to_the_first(string text, double x, double y)
    {
        var p = SvgValues.Transform(text)!.Value.Apply(new(1, 1));
        Assert.Equal((x, y), (Math.Round(p.X, 6), Math.Round(p.Y, 6)));
    }

    [Theory, InlineData("translate(1,2,3)"), InlineData("rotate(1 2)"), InlineData("turn(3)"), InlineData("scale(2"), InlineData("scale 2"), InlineData("scale(a)"), InlineData("translate(1em)")]
    public void Wrong_transformations_are_ignored_as_a_whole(string text) => Assert.Null(SvgValues.Transform(text));

    [Fact]
    public void Lists_can_end_with_a_comma()
    {
        Assert.Equal([1, 2, -3, 4], SvgValues.Numbers(" 1,2 -3\n4, "));
        Assert.All(["1,,2", "1 2 x", "5mm", "x", ""], t => Assert.Empty(SvgValues.Numbers(t)));
        Assert.Equal([5, 96], SvgValues.Lengths("5,1in,")!.Select(l => l.Value));
        Assert.Null(SvgValues.Lengths("5 x"));
        Assert.Equal("M1 2 L3 4 Z", Show(SvgPath.ReadPoints("1,2 3,4 5", isClosed: true)));
        Assert.True(SvgPath.ReadPoints("1,2", isClosed: false).IsEmpty);
    }

    [Fact]
    public void Paths_know_their_bounds_and_length()
    {
        // The control points of this curve are outside of it.
        var area = SvgPath.Read("M0 0 C0 40 100 40 100 0").Bounds()!.Value;
        Assert.Equal((0, 0, 100, 30), (area.Left, area.Top, area.Right, Math.Round(area.Bottom, 6)));
        var circle = VectorPath.Ellipse(50, 50, 10, 10);
        Assert.Equal((40, 40, 60, 60), circle.Bounds() is { } b ? (Math.Round(b.Left, 3), Math.Round(b.Top, 3), Math.Round(b.Right, 3), Math.Round(b.Bottom, 3)) : default);
        Assert.Equal(20 * Math.PI, circle.Length(), 0.05);
        Assert.Equal(40, VectorPath.Rectangle(1, 1, 10, 10).Length(), 1e-9);
        Assert.Null(new VectorPath().Bounds());
    }
}
