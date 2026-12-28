using Folikon.Core.Drawing;
using static Folikon.Core.Tests.Images.Svg.SvgTest;

namespace Folikon.Core.Tests.Images.Svg;

public class SvgGradientTests
{
    private const string Stops = "<stop offset='0' stop-color='red'/><stop offset='1' stop-color='blue'/>";

    [Theory]
    [InlineData("<linearGradient id='g'>S</linearGradient>", "0 0 1 0 | 20 0 0 40 10 30")]
    [InlineData("<linearGradient id='g' x1='10%' x2='.5' y2='1'>S</linearGradient>", "0.1 0 0.5 1 | 20 0 0 40 10 30")]
    [InlineData("<linearGradient id='g' gradientUnits='userSpaceOnUse' x1='5' x2='50%'>S</linearGradient>", "5 0 50 0 | 1 0 0 1 0 0")]
    [InlineData("<linearGradient id='g' gradientUnits='userSpaceOnUse' x2='9' gradientTransform='translate(3 4)'>S</linearGradient>", "0 0 9 0 | 1 0 0 1 3 4")]
    [InlineData("<linearGradient id='a'>S</linearGradient><linearGradient id='g' href='#a' x2='.5'/>", "0 0 0.5 0 | 20 0 0 40 10 30")]
    [InlineData("<linearGradient id='g' xlink:href='#a'/><linearGradient id='a' x2='.5'>S</linearGradient>", "0 0 0.5 0 | 20 0 0 40 10 30")]
    [InlineData("<radialGradient id='g'>S</radialGradient>", "0.5 0.5 0 0.5 0.5 0.5 | 20 0 0 40 10 30")]
    [InlineData("<radialGradient id='g' cx='.4' cy='.3' r='.6' fx='.5' fr='.1'>S</radialGradient>", "0.5 0.3 0.1 0.4 0.3 0.6 | 20 0 0 40 10 30")]
    // The focus cannot leave the circle.
    [InlineData("<radialGradient id='g' fx='3'>S</radialGradient>", "0.9995 0.5 0 0.5 0.5 0.5 | 20 0 0 40 10 30")]
    [InlineData("<radialGradient id='g' href='#a' r='1'/><linearGradient id='a' x2='.5' cx='9'>S</linearGradient>", "0.5 0.5 0 0.5 0.5 1 | 20 0 0 40 10 30")]
    public void Gradients_are_placed_on_their_shape(string gradient, string expected) => Assert.Equal(expected, Show(Fill(gradient)));

    [Fact]
    public void Colours_can_come_from_everywhere()
    {
        static string Read(string stops) => string.Join(" ", ((Paint.Gradient)Fill($"<style>.s{{stop-color:lime;stop-opacity:.5}}</style><g color='red'><linearGradient id='g' stop-color='blue'>{stops}</linearGradient></g>")).Stops
            .Select(s => FormattableString.Invariant($"{s.Offset}:{Hex(s.Color)}:{Math.Round(s.Opacity, 3)}")));
        Assert.Equal("0:#000000:1 1:#00FF00:0.5", Read("<stop/><stop offset='100%' class='s'/>"));
        Assert.Equal("0:#FF0000:1 0.5:#0000FF:1", Read("<stop stop-color='currentColor'/><stop offset='.5' stop-color='inherit'/>"));
        // A stop cannot be before the last one, and opacities are multiplied.
        Assert.Equal("0.7:#00FF00:0.5 0.7:#0000FF:0.25 1:#000000:1", Read("<stop offset='.7' class='s'/><stop offset='.2' stop-color='#0000FF80' stop-opacity='.498'/><stop offset='7'/>"));
    }

    [Fact]
    public void Gradients_without_a_direction_are_one_colour()
    {
        Assert.Equal("#0000FF", Hex(((Paint.Solid)Fill($"<linearGradient id='g' x2='0'>{Stops}</linearGradient>")).Color));
        Assert.Equal("#0000FF", Hex(((Paint.Solid)Fill($"<radialGradient id='g' r='0'>{Stops}</radialGradient>")).Color));
        Assert.Equal("#FF0000", Hex(((Paint.Solid)Fill("<linearGradient id='g'><stop stop-color='red'/></linearGradient>")).Color));
        Assert.Empty(Picture("<linearGradient id='g'/><rect width='9' height='9' fill='url(#g)'/>").Steps);
        // What comes after the address is for this case.
        Assert.Equal("#008000", Colors(Picture("<linearGradient id='g'/><rect width='9' height='9' fill='url(#g) green'/>")));
    }

    [Theory, InlineData("spreadMethod", "spreadMethod='reflect'"), InlineData("spreadMethod", "spreadMethod='repeat'"), InlineData("color-interpolation", "color-interpolation='linearRGB'")]
    public void Repeating_gradients_are_named(string name, string attribute)
    {
        var reported = new List<Diagnostic>();
        Assert.IsType<Paint.Linear>(Fill($"<linearGradient id='g' {attribute}>S</linearGradient>", reported));
        Assert.Contains($"'{name}'", Assert.Single(reported).Message);
        Assert.Equal("FOL010", reported[0].Code);
        reported.Clear();
        Fill("<linearGradient id='g' spreadMethod='pad'>S</linearGradient>", reported);
        Assert.Empty(reported);
    }

    [Fact]
    public void Gradients_that_need_each_other_end()
    {
        Assert.Empty(Picture("<linearGradient id='g' href='#a'/><linearGradient id='a' href='#g'/><rect width='9' height='9' fill='url(#g)'/>").Steps);
        Assert.Equal("0 0 1 0 | 20 0 0 40 10 30", Show(Fill("<linearGradient id='g' href='#g'>S</linearGradient>")));
    }

    private static Paint Fill(string gradient, List<Diagnostic>? reported = null) =>
        ((DrawingStep.Fill)Assert.Single(Picture(gradient.Replace("S<", $"{Stops}<", StringComparison.Ordinal) + "<rect x='10' y='30' width='20' height='40' fill='url(#g)'/>", reported).Steps)).Paint;

    private static string Show(Paint paint)
    {
        var gradient = Assert.IsType<Paint.Gradient>(paint, exactMatch: false);
        double[] place = gradient switch { Paint.Linear l => [l.X1, l.Y1, l.X2, l.Y2], Paint.Radial r => [r.FocusX, r.FocusY, r.FocusRadius, r.X, r.Y, r.Radius], _ => [] };
        var m = gradient.Matrix;
        return string.Join(" ", place.Select(Round)) + " | " + string.Join(" ", new[] { m.A, m.B, m.C, m.D, m.E, m.F }.Select(Round));
        static string Round(double value) => FormattableString.Invariant($"{Math.Round(value, 5)}");
    }
}
