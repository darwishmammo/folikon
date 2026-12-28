using System.Text;
using Folikon.Core.Drawing;
using Folikon.Core.Images;
using static Folikon.Core.Tests.Images.Svg.SvgTest;

namespace Folikon.Core.Tests.Images.Svg;

public class SvgImageTests
{
    // Two by one pixels.
    private static readonly string Png = "data:image/png;base64," + Convert.ToBase64String(TestImages.BuildPng(2, 1, 2, [0, 255, 0, 0, 0, 255, 0]));

    [Theory]
    [InlineData("", "2 0 0 1 0 0")]
    [InlineData("width='40'", "40 0 0 20 0 0")]
    [InlineData("height='40'", "80 0 0 40 0 0")]
    [InlineData("x='5' y='6' width='40' height='40'", "40 0 0 20 5 16")]
    [InlineData("width='40' height='40' preserveAspectRatio='none'", "40 0 0 40 0 0")]
    [InlineData("width='40' height='40' preserveAspectRatio='xMinYMin'", "40 0 0 20 0 0")]
    [InlineData("width='40' height='40' preserveAspectRatio='xMaxYMax slice'", "80 0 0 40 -40 0")]
    [InlineData("width='50%' height='10' transform='scale(2)'", "40 0 0 20 30 0")]
    public void Pictures_inside_pictures(string attributes, string expected)
    {
        var steps = Picture($"<image href='{Png}' {attributes}/>").Steps;
        var image = Assert.Single(All(steps).OfType<DrawingStep.Image>());
        Assert.Equal(attributes.Contains("slice", StringComparison.Ordinal), steps[0] is DrawingStep.Clip);
        Assert.Equal((2, 1), (image.Picture.Width, image.Picture.Height));
        Assert.Equal(expected, FormattableString.Invariant($"{image.Matrix.A} {image.Matrix.B} {image.Matrix.C} {image.Matrix.D} {image.Matrix.E} {image.Matrix.F}"));
    }

    [Fact]
    public void Images_can_be_written_in_several_ways()
    {
        var reported = new List<Diagnostic>();
        var broken = Png.Insert(40, "\n  ").Replace("+", "%2B", StringComparison.Ordinal);
        var svg = Uri.EscapeDataString("<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 5 5'><rect width='5' height='5' mask='a'/></svg>");
        var steps = Picture($"<image xlink:href='{broken}'/><image href='data:image/svg+xml,{svg}' opacity='.5'/><image href='data:;base64,{Convert.ToBase64String(Encoding.UTF8.GetBytes("<svg width='3' height='3'/>"))}'/>", reported).Steps;
        Assert.Equal(["RasterImage", "VectorPicture", "VectorPicture"], steps.Cast<DrawingStep.Image>().Select(i => i.Picture.GetType().Name));
        Assert.Equal(0.5, ((DrawingStep.Image)steps[1]).Opacity);
        // Warnings come from pictures inside as well.
        Assert.Contains("'mask'", Assert.Single(reported).Message);
        // An image that is used often is only read once.
        steps = Picture($"<image id='i' href='{Png}'/><use href='#i' x='5'/>").Steps;
        Assert.Same(((DrawingStep.Image)steps[0]).Picture, ((DrawingStep.Image)steps[1]).Picture);
    }

    [Theory, InlineData("data:image/png;base64,AAAA"), InlineData("data:image/png;base64,***"), InlineData("data:image/gif;base64,R0lGODlhAQABAAAAACw="), InlineData("data:image/png;base64"), InlineData("data:image/svg+xml,%3Csvg"), InlineData("picture.png"), InlineData("https://example.org/a.png")]
    public void Damaged_and_other_images_are_left_out(string link)
    {
        var reported = new List<Diagnostic>();
        Assert.Equal("#FF0000", Colors(Picture($"<image href='{link}' width='5' height='5'/><image href='{link}' width='5' height='5'/><rect width='9' height='9' fill='red'/>", reported)));
        Assert.Equal("FOL010", Assert.Single(reported).Code);
    }

    [Fact]
    public void Pictures_cannot_be_inside_each_other_without_end()
    {
        var reported = new List<Diagnostic>();
        var svg = "<svg viewBox='0 0 5 5'><rect width='5' height='5'/></svg>";
        for (var i = 0; i < 8; i++) svg = $"<svg viewBox='0 0 5 5'><image href='data:image/svg+xml;base64,{Convert.ToBase64String(Encoding.UTF8.GetBytes(svg))}'/></svg>";
        Load(svg, reported);
        Assert.Contains("inside each other", Assert.Single(reported).Message);
    }

    [Fact]
    public void Clipping_paths_follow_the_shape()
    {
        const string clip = "<clipPath id='c' clipPathUnits='objectBoundingBox'><rect width='.5' height='1'/></clipPath>";
        static string Area(string content) => Show(((DrawingStep.Clip)Assert.Single(Picture(content).Steps)).Path);
        Assert.Equal("M20 10 L30 10 L30 40 L20 40 Z", Area($"{clip}<rect x='20' y='10' width='20' height='30' clip-path='url(#c)'/>"));
        // The box around a group contains everything in it, wherever that is moved.
        Assert.Equal("M20 10 L45 10 L45 80 L20 80 Z", Area($"{clip}<g clip-path='url(#c)'><rect x='20' y='10' width='20' height='30'/><g transform='translate(50 60)'><circle r='20' visibility='hidden'/></g></g>"));
        Assert.Equal("M40 20 L60 20 L60 80 L40 80 Z", Area($"{clip}<rect x='20' y='10' width='20' height='30' clip-path='url(#c)' transform='scale(2)'/>"));
        // What is completely outside is not there, and neither is anything behind a path without shapes.
        Assert.Empty(Picture("<clipPath id='c'/><rect width='9' height='9' clip-path='url(#c)'/>").Steps);
        Assert.Single(Picture("<rect width='9' height='9' clip-path='url(#missing)'/>").Steps.OfType<DrawingStep.Fill>());
    }
}
