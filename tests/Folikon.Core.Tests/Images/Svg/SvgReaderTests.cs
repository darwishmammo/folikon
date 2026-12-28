using Folikon.Core.Drawing;
using static Folikon.Core.Tests.Images.Svg.SvgTest;

namespace Folikon.Core.Tests.Images.Svg;

public class SvgReaderTests
{
    [Fact]
    public void Nothing_is_loaded_from_elsewhere()
    {
        var reported = new List<Diagnostic>();
        var picture = Picture("<use href='https://example.org/a.svg#x'/><use xlink:href='file:///etc/passwd#x'/><use href='other.svg#x'/><rect width='9' height='9' fill='url(https://example.org/a.svg#g) red'/>", reported);
        Assert.Equal("#FF0000", Colors(picture));
        var warning = Assert.Single(reported);
        Assert.Equal("FOL010", warning.Code);
        Assert.Contains("https://example.org/a.svg#x", warning.Message);
    }

    [Theory]
    [InlineData("filter", "<filter id='f'/><rect filter='url(#f)' width='9' height='9'/><g style='filter:blur(2px)'/>")]
    [InlineData("mask", "<mask id='m'/><rect mask='url(#m)' width='9' height='9'/><rect mask='url(#m)' width='9' height='9'/>")]
    [InlineData("pattern", "<pattern id='p'/><rect fill='url(#p)' width='9' height='9'/><rect stroke='url(#p)' width='9' height='9'/>")]
    [InlineData("marker", "<marker id='a'/><path d='M0 0h5' marker-end='url(#a)' marker-start='url(#a)'/>")]
    [InlineData("foreignObject", "<foreignObject width='9' height='9'><div xmlns='http://www.w3.org/1999/xhtml'>a</div></foreignObject><foreignObject/>")]
    [InlineData("script", "<script>alert(1)</script><g><script href='a.js'/></g>")]
    [InlineData("animate", "<rect width='9' height='9'><animate attributeName='x' to='5'/></rect><circle r='4'><animate/></circle>")]
    [InlineData("mix-blend-mode", "<g style='mix-blend-mode:multiply'/><g style='mix-blend-mode:screen'/>")]
    public void Unsupported_features_are_named_once(string feature, string content)
    {
        var reported = new List<Diagnostic>();
        Picture(content, reported);
        var warning = Assert.Single(reported);
        Assert.Equal("FOL010", warning.Code);
        Assert.Contains($"'{feature}'", warning.Message);
    }

    [Fact]
    public void Usual_files_give_no_warnings()
    {
        var reported = new List<Diagnostic>();
        Picture("""
            <title>a</title><desc>b</desc><metadata><x xmlns="urn:x"/></metadata><defs><rect id="r" width="9" height="9"/></defs>
            <rect filter="none" mask="none" marker-end="none" style="mix-blend-mode:normal;isolation:auto" width="9" height="9"/>
            <switch><foreignObject width="9" height="9"/><use href="#r"/></switch>
            <namedview xmlns="http://sodipodi.sourceforge.net/DTD/sodipodi-0.dtd" pagecolor="#ffffff"/><view id="v"/>
            """, reported);
        Assert.Empty(reported);
    }

    [Theory]
    [InlineData("width='200' height='100'", 200, 100)]
    [InlineData("width='2in' height='72pt'", 192, 96)]
    [InlineData("viewBox='0 0 30 20'", 30, 20)]
    [InlineData("viewBox='0 0 30 20' width='60'", 60, 40)]
    [InlineData("viewBox='0 0 30 20' height='10'", 15, 10)]
    [InlineData("viewBox='0 0 30 20' width='100%' height='100%'", 30, 20)]
    [InlineData("viewBox='0,0,30,20' width='60' height='60'", 60, 60)]
    [InlineData("viewBox='0 0 30 20' style='width:90px'", 90, 60)]
    [InlineData("width='10em' height='5em' font-size='20'", 200, 100)]
    public void The_size_comes_from_the_first_element(string attributes, double width, double height)
    {
        var picture = Load($"<svg xmlns='http://www.w3.org/2000/svg' {attributes}/>");
        Assert.Equal((width, height), (picture.Width, picture.Height));
    }

    [Theory]
    [InlineData("", "M25 0 L75 0 L75 50 L25 50 Z")]
    [InlineData("xMinYMin", "M0 0 L50 0 L50 50 L0 50 Z")]
    [InlineData("xMaxYMax meet", "M50 0 L100 0 L100 50 L50 50 Z")]
    [InlineData("none", "M0 0 L100 0 L100 50 L0 50 Z")]
    [InlineData("xMidYMid slice", "M0 -25 L100 -25 L100 75 L0 75 Z")]
    [InlineData("xMidYMax slice", "M0 -50 L100 -50 L100 50 L0 50 Z")]
    public void Pictures_keep_their_proportions(string how, string expected)
    {
        var attribute = how.Length > 0 ? $"preserveAspectRatio='{how}'" : "";
        var picture = Load($"<svg xmlns='http://www.w3.org/2000/svg' width='100' height='50' viewBox='10 10 20 20' {attribute}><rect x='10' y='10' width='20' height='20'/></svg>");
        Assert.Equal(expected, Show(((DrawingStep.Fill)Assert.Single(picture.Steps)).Path));
    }

    [Fact]
    public void Pieces_of_websites_work_without_a_namespace() =>
        Assert.Equal("#FF0000", Colors(Load("<svg viewBox='0 0 9 9'><rect width='9' height='9' fill='red'/></svg>")));

    [Fact]
    public void Other_files_are_named()
    {
        Assert.Contains("'html'", Assert.Throws<ImageException>(() => Load("<html/>")).Message);
        Assert.Contains("line 2", Assert.Throws<ImageException>(() => Load("<svg>\n<g></svg>")).Message);
        Assert.Throws<ImageException>(() => Load("< not xml"));
    }

    [Fact]
    public void Lines_get_the_shape_that_their_place_gives_them()
    {
        // Enlarged evenly, the pen gets wider. Enlarged in one direction only, it is no longer round.
        var stroke = (DrawingStep.Stroke)Assert.Single(Picture("<path d='M0 0h5' stroke='red' stroke-width='2' stroke-dasharray='1 2 3' stroke-dashoffset='4' stroke-linecap='round' stroke-linejoin='bevel' stroke-miterlimit='7' transform='scale(3 1)' fill='none'/>").Steps);
        Assert.Equal((2, LineCap.Round, LineJoin.Bevel, 7, 4), (stroke.Pen.Width, stroke.Pen.Cap, stroke.Pen.Join, stroke.Pen.MiterLimit, stroke.Pen.DashOffset));
        Assert.Equal([1, 2, 3, 1, 2, 3], stroke.Pen.Dashes);
        Assert.Equal(new(3, 0, 0, 1, 0, 0), stroke.Matrix);
        // Some programs want lines that are always equally wide.
        var fixedWidth = (DrawingStep.Stroke)Assert.Single(Picture("<path d='M0 0h5' stroke='red' stroke-width='2' vector-effect='non-scaling-stroke' transform='scale(3)' fill='none'/>").Steps);
        Assert.Equal((Matrix.Identity, "M0 0 L15 0", 2), (fixedWidth.Matrix, Show(fixedWidth.Path), fixedWidth.Pen.Width));
    }

    [Fact]
    public void Lines_can_be_behind_areas()
    {
        static string Kinds(string more) => string.Join(" ", Picture($"<rect width='9' height='9' stroke='red' {more}/>").Steps.Select(s => s.GetType().Name));
        Assert.Equal("Fill Stroke", Kinds(""));
        Assert.Equal("Stroke Fill", Kinds("paint-order='stroke'"));
    }

    [Fact]
    public void One_shape_alone_needs_no_group()
    {
        Assert.Equal(0.25, ((Paint.Solid)((DrawingStep.Fill)Assert.Single(Picture("<g opacity='.5'><rect width='9' height='9' fill-opacity='50%'/></g>").Steps)).Paint).Opacity);
        Assert.IsType<DrawingStep.Group>(Assert.Single(Picture("<g opacity='.5'><rect width='9' height='9' stroke='red'/></g>").Steps));
        Assert.Empty(Picture("<g opacity='0'><rect width='9' height='9'/></g>").Steps);
    }
}
