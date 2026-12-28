using Folikon.Core.Documents;
using Folikon.Core.Drawing;
using Folikon.Core.Fonts;
using Folikon.Tests.Shared;
using static Folikon.Core.Tests.Images.Svg.SvgTest;

namespace Folikon.Core.Tests.Images.Svg;

public class SvgTextTests
{
    private static readonly BuiltInPictureFonts Fonts = new();

    /// <summary>Charts often give a place for each letter, measured in a font that the document does not have.</summary>
    [Fact]
    public void Letters_placed_for_another_font_are_spaced_evenly()
    {
        const string places = "x='10, 30, 45, 48, 70, ' y='50, '";
        // In the same font, each letter is where the file says.
        var exact = LayOut($"<text font-family=\"'Noto Sans', sans-serif\" font-size='20' {places}>Will!</text>");
        Assert.Equal([10, 30, 45, 48, 70], exact.Select(p => Math.Round(p.X, 3)));

        var even = Assert.Single(LayOut($"<text font-family='Segoe UI' font-size='20' {places}>Will!</text>"));
        Assert.Equal((10, 50, "Will!"), (even.X, even.Y, even.Run.Text));
        // The first and the last letter are in their places, and all gaps between letters are equally large.
        var starts = Starts(even);
        Assert.Equal(70, starts[^1], 0.05);
        var gaps = even.Run.Glyphs.SkipLast(1).Select(g => g.AdvanceX - even.Run.Font.GetAdvance(g.GlyphId)).ToList();
        Assert.InRange(gaps.Max() - gaps.Min(), 0, 30);

        // With several heights or a place for only some letters, everything stays as it is.
        Assert.Equal(5, LayOut("<text font-family='Segoe UI' x='10 30 45 48 70' y='50 51'>Will!</text>").Count);
        Assert.Equal(3, LayOut("<text font-family='Segoe UI' x='10 30 45' y='50'>Will!</text>").Count);
    }

    [Theory]
    [InlineData("<text>\n\t\t\t-0,5\n\t</text>", "-0,5")]
    [InlineData("<text>  a \n  b  </text>", "a b")]
    [InlineData("<text>a <tspan> b </tspan> c</text>", "a |b |c")]
    [InlineData("<text>\n<tspan>\n a\n</tspan>\n</text>", "a")]
    [InlineData("<text xml:space='preserve'> a  b </text>", " a  b ")]
    [InlineData("<text style='white-space:pre'> a\nb </text>", " a b ")]
    [InlineData("<text><![CDATA[a < b]]> &amp; &#x20AC;</text>", "a < b & €")]
    [InlineData("<text>a<tspan display='none'>b</tspan><title>c</title><desc>d</desc>e</text>", "ae")]
    [InlineData("<text>a<a href='#x'>b</a><tspan xmlns='urn:other'>c</tspan></text>", "a|b")]
    [InlineData("<text>   </text>", "")]
    [InlineData("<text/>", "")]
    public void Spaces_and_line_breaks_in_the_file_do_not_matter(string text, string expected) =>
        Assert.Equal(expected, string.Join("|", Picture(text).Texts.Select(t => t.Text)));

    [Theory]
    [InlineData("", 50), InlineData("text-anchor='middle'", 40), InlineData("text-anchor='end'", 30), InlineData("text-anchor='wrong'", 50)]
    [InlineData("text-anchor='end' letter-spacing='5'", 25), InlineData("text-anchor='end' textLength='40'", 10), InlineData("dx='7'", 57), InlineData("text-anchor='end' dx='7'", 37)]
    public void Text_can_be_centred_or_end_at_its_place(string attributes, double left)
    {
        // Both letters are 572 of 1000 units wide, so that they are 20 pixels wide together.
        var size = 10 / 0.572;
        var first = LayOut(FormattableString.Invariant($"<text x='50' y='20' font-size='{size}' {attributes}>00</text>"))[0];
        Assert.Equal(left, first.X, 0.05);
    }

    [Theory]
    [InlineData("", 0), InlineData("middle", 0.268), InlineData("central", 0.388), InlineData("hanging", 0.8552), InlineData("text-before-edge", 1.069), InlineData("ideographic", -0.293), InlineData("mathematical", 0.5345)]
    public void The_height_of_a_text_can_belong_to_other_parts_of_its_letters(string baseline, double below)
    {
        Assert.Equal(50 + 100 * below, LayOut($"<text y='50' font-size='100' dominant-baseline='{baseline}'>a</text>")[0].Y, 0.06);
        Assert.Equal(50 + 100 * below, LayOut($"<text y='50' font-size='100'>\n<tspan alignment-baseline='{baseline}'>a</tspan></text>")[0].Y, 0.06);
    }

    [Fact]
    public void Letters_can_be_higher_and_lower()
    {
        var parts = LayOut("<text y='50' font-size='10'>m<tspan baseline-shift='super' font-size='7'>2</tspan><tspan baseline-shift='sub'>x</tspan><tspan baseline-shift='30%'>y</tspan>z</text>");
        Assert.Equal([50, 46, 52, 47, 50], parts.Select(p => Math.Round(p.Y, 3)));
    }

    [Theory]
    [InlineData("font-weight='bold'", true, false), InlineData("font-weight='600'", true, false), InlineData("font-weight='500'", false, false), InlineData("font-weight='bolder'", true, false)]
    [InlineData("font-style='italic'", false, true), InlineData("font-style='oblique' font-weight='900'", true, true), InlineData("style='font:italic 700 12px/1.5 Arial, sans-serif'", true, true)]
    [InlineData("style='font:12px Arial'", false, false), InlineData("font-family='MyriadPro-BoldIt'", true, false), InlineData("font-family='Arial-BoldItalicMT'", true, true)]
    public void Styles_choose_the_font(string attributes, bool isBold, bool isItalic)
    {
        var span = Assert.Single(Picture($"<text {attributes}>a</text>").Texts);
        Assert.Equal((isBold, isItalic), (span.IsBold, span.IsItalic));
    }

    [Fact]
    public void The_short_form_for_fonts_sets_everything()
    {
        var span = Assert.Single(Picture("<g font-weight='bold' font-style='italic'><text style='font: 14px \"Open Sans\", Arial'>a</text></g>").Texts);
        Assert.Equal((14, "Open Sans", false, false), (span.Size, span.FontName, span.IsBold, span.IsItalic));
    }

    /// <summary>Distances between pairs such as "Te" stay as the font wants them, also where the colour changes.</summary>
    [Fact]
    public void Letters_keep_their_distance_across_colours()
    {
        var whole = LayOut("<text font-size='100'>Text</text>");
        var divided = LayOut("<text font-size='100'>T<tspan fill='red'>e</tspan>xt</text>");
        Assert.Single(whole);
        Assert.Equal(3, divided.Count);
        Assert.Equal(Starts(whole[0]), divided.SelectMany(Starts).Select(s => Math.Round(s, 6)));
    }

    [Fact]
    public void Text_in_pictures_can_be_found_and_copied()
    {
        var stream = new MemoryStream();
        var document = new DocumentWriter(stream, SampleDocuments.Properties("Text", "de"));
        var figure = document.Root.AddChild(StructureType.Figure);
        figure.Description = "Sales by region";
        document.BeginPage(200, 200).DrawImage(figure, Picture("<text x='5' y='20' font-size='10'>Umsatz</text><text x='5' y='50' font-size='10' stroke='white' paint-order='stroke' transform='rotate(-90)'>Größe</text><text x='5' y='80' letter-spacing='3' font-size='10'>Süd</text>"), 0, 0, 200, 200);
        document.Finish();
        using var pdf = new PdfInspector(stream.ToArray());
        // The outline of the second text is drawn for itself, but whoever copies the text gets it once.
        Assert.Contains("Umsatz", pdf.Pdf.GetPage(1).Text);
        Assert.Contains("Süd", pdf.Pdf.GetPage(1).Text);
        var form = pdf.Get<UglyToad.PdfPig.Tokens.StreamToken>(pdf.Catalog, "Pages/Kids/0/Resources/XObject/Fm1");
        Assert.Equal(1, PdfInspector.Text(form).Split("/ActualText()").Length - 1);
        // Screen readers read the description instead.
        Assert.Equal("Figure", Assert.Single(Tag.Read(pdf).Children).Type);
    }

    [Fact]
    public void Unsupported_text_is_named()
    {
        static string Feature(string content)
        {
            var reported = new List<Diagnostic>();
            Picture($"<path id='p' d='M0 0h50'/>{content}", reported);
            return Assert.Single(reported).Message.Split('\'')[1];
        }
        Assert.Equal("textPath", Feature("<text><textPath href='#p'>a</textPath></text>"));
        Assert.Equal("tref", Feature("<text><tref href='#p'/>a</text>"));
        Assert.Equal("text-decoration", Feature("<text text-decoration='underline'>a</text>"));
        Assert.Equal("writing-mode", Feature("<text writing-mode='vertical-rl'>a</text>"));
    }

    /// <summary>One wrong character in a file from another program must not stop the document.</summary>
    [Fact]
    public void Characters_that_are_none_are_replaced()
    {
        Assert.Equal("a b c", Assert.Single(Picture("<text>a&#x85;b&#x2028;c</text>").Texts).Text);
        Assert.Equal("\U0001F600", Assert.Single(Picture("<text x='1 2 3'>&#x1F600;</text>").Texts).Text);
        Assert.Equal(2, LayOut("<text x='1 2' font-family='Noto Sans'>&#x1F600;b</text>").Count);
    }

    [Fact]
    public void Gradients_follow_the_whole_text()
    {
        const string gradient = "<linearGradient id='g'><stop stop-color='red'/><stop offset='1' stop-color='blue'/></linearGradient>";
        var text = (DrawingStep.Text)Assert.Single(Picture($"{gradient}<text x='10' y='50' font-size='20' fill='url(#g)'>ab<tspan>cd</tspan></text>").Steps);
        var paint = Assert.IsType<Paint.Linear>(text.Spans[0].Fill);
        Assert.True(paint.IsForBox);
        var placed = PictureText.LayOut(text, Fonts);
        var box = PictureText.BoundsOf(placed, Matrix.Identity)!.Value;
        Assert.Equal((10, 50 - 20 * 1.069, 50 + 20 * 0.293), (box.Left, Math.Round(box.Top, 6), Math.Round(box.Bottom, 6)));
        Assert.Equal((box.Width, box.Left), (paint.PlaceOn(box, Matrix.Identity)!.Matrix.A, paint.PlaceOn(box, Matrix.Identity)!.Matrix.E));
        // An outline with a gradient would be invisible in Chrome, so it has one colour.
        var reported = new List<Diagnostic>();
        var outlined = (DrawingStep.Text)Assert.Single(Picture($"{gradient}<text fill='none' stroke='url(#g)'>a</text>", reported).Steps);
        Assert.IsType<Paint.Solid>(outlined.Spans[0].Stroke);
        Assert.Single(reported);
    }

    /// <summary>Paper is light. The dark colours are for screens at night.</summary>
    [Theory, InlineData("light-dark(#ff0000, #000000)"), InlineData("var(--x, light-dark(red, blue))"), InlineData("light-dark(rgb(255, 0, 0), var(--dark, #121212))"), InlineData("color-mix(in srgb, red, blue)"), InlineData("var(--missing)")]
    public void New_kinds_of_colours_do_not_hide_the_old_ones(string color) =>
        Assert.Equal("#FF0000", Colors(Picture($"<rect width='9' height='9' fill='red' style='fill: {color}'/>")));

    private static IReadOnlyList<PlacedText> LayOut(string text) => PictureText.LayOut((DrawingStep.Text)Assert.Single(Picture(text).Steps), Fonts);

    /// <summary>Where each glyph begins.</summary>
    private static List<double> Starts(PlacedText text)
    {
        var (starts, x) = (new List<double>(), text.X);
        foreach (var glyph in text.Run.Glyphs)
        {
            starts.Add(Math.Round(x, 6));
            x += glyph.AdvanceX * text.Span.Size / text.Run.Font.UnitsPerEm;
        }
        return starts;
    }
}
