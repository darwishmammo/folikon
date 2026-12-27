using Folikon.Core.Documents;
using Folikon.Core.Fonts;
using Folikon.Core.Tests.Fonts;
using Folikon.Tests.Shared;
using UglyToad.PdfPig.Tokens;

namespace Folikon.Core.Tests.Documents;

public class DocumentWriterTests
{
    private static readonly RgbColor Black = new(0, 0, 0);

    [Theory, InlineData("one-page"), InlineData("cff-font"), InlineData("eu-languages")]
    public void Text_can_be_copied_out_exactly_as_it_was_drawn(string sample)
    {
        using var pdf = new PdfInspector(Write(SampleDocuments.All[sample]));

        var expected = string.Concat(SampleDocuments.TextOf(sample));
        // Source Sans shows a no-break space with the glyph of a normal space. The file says which one is
        // meant (see the next test), but PdfPig does not use that information.
        if (sample == "cff-font") expected = expected.Replace('\u00A0', ' ');
        Assert.Equal(expected, pdf.Pdf.GetPage(1).Text);
        Assert.Equal(sample == "eu-languages" ? "EU languages" : SampleDocuments.Heading, pdf.Pdf.Information.Title);
    }

    [Fact]
    public void Stores_the_real_text_where_the_font_cannot_express_it()
    {
        using var pdf = new PdfInspector(Write(SampleDocuments.WriteCffFont));

        var actualTexts = pdf.Pdf.GetPage(1).GetMarkedContents().SelectMany(m => m.Children.Prepend(m)).Select(m => m.ActualText).Where(t => t is not null);

        Assert.Equal(["\u00A0", "\u00A0", "m\u0303"], actualTexts);
    }

    [Fact]
    public void Catalog_has_everything_the_standards_ask_for()
    {
        using var pdf = new PdfInspector(Write(SampleDocuments.WriteOnePage));
        var catalog = pdf.Catalog;

        Assert.True(pdf.Get<BooleanToken>(catalog, "MarkInfo/Marked").Data);
        Assert.Equal("de-DE", pdf.Get<StringToken>(catalog, "Lang").Data);
        Assert.True(pdf.Get<BooleanToken>(catalog, "ViewerPreferences/DisplayDocTitle").Data);
        Assert.Equal("GTS_PDFA1", pdf.Name(catalog, "OutputIntents/0/S"));
        Assert.Equal(736, PdfInspector.Content(pdf.Get<StreamToken>(catalog, "OutputIntents/0/DestOutputProfile")).Length);
        // Metadata stays readable for programs that search files without understanding PDF.
        Assert.Contains("<pdfaid:part>3</pdfaid:part>", System.Text.Encoding.UTF8.GetString(pdf.Get<StreamToken>(catalog, "Metadata").Data.ToArray()));
    }

    [Fact]
    public void Structure_describes_headings_and_paragraphs_in_order()
    {
        using var pdf = new PdfInspector(Write(SampleDocuments.WriteOnePage));

        var document = pdf.Get(pdf.Catalog, "StructTreeRoot/K");
        Assert.Equal("Document", pdf.Name(document, "S"));
        var children = pdf.Get<ArrayToken>(document, "K").Data;
        Assert.Equal(["H1", "P", "P"], children.Select(c => pdf.Name(c, "S")));
        // The first paragraph has two lines, which are numbered after the heading.
        Assert.Equal([1, 2], pdf.Get<ArrayToken>(children[1], "K").Data.Select(k => ((NumericToken)k).Int));
        // The page leads back from each piece of content to its element.
        var parents = pdf.Get<ArrayToken>(pdf.Catalog, "StructTreeRoot/ParentTree/Nums/1").Data;
        Assert.Equal([children[0], children[1], children[1], children[2]], parents);
    }

    [Fact]
    public void A_paragraph_can_continue_on_the_next_page()
    {
        using var pdf = new PdfInspector(Write(stream =>
        {
            var document = new DocumentWriter(stream, SampleDocuments.Properties("Two pages", "en"));
            var paragraph = document.Root.AddChild(StructureType.Paragraph);
            foreach (var text in new[] { "First ", "second" })
                document.BeginPage(200, 100).DrawText(paragraph, 10, 20, 12, Black, Shape(text));
            document.Finish();
        }));

        Assert.Equal(["First ", "second"], pdf.Pdf.GetPages().Select(p => p.Text));
        var paragraph = pdf.Get(pdf.Catalog, "StructTreeRoot/K/K/0");
        var content = pdf.Get<ArrayToken>(paragraph, "K").Data;
        Assert.Equal(0, Assert.IsType<NumericToken>(content[0]).Int);
        Assert.Equal("MCR", pdf.Name(content[1], "Type"));
        var pages = pdf.Get<ArrayToken>(pdf.Catalog, "Pages/Kids").Data;
        Assert.Equal((pages[0], pages[1]), (((DictionaryToken)paragraph).Data["Pg"], ((DictionaryToken)content[1]).Data["Pg"]));
        Assert.Equal([0, 1], pages.Select(p => pdf.Number(p, "StructParents")));
    }

    [Fact]
    public async Task Writes_to_streams_that_only_accept_data_and_leaves_them_open()
    {
        var expected = Write(SampleDocuments.WriteOnePage);

        var stream = new WriteOnlyStream();
        SampleDocuments.WriteOnePage(stream);
        Assert.Equal(expected, stream.Written.ToArray());
        Assert.False(stream.IsDisposed);

        // ASP.NET Core responses refuse synchronous writes.
        var response = new WriteOnlyStream { AllowsSynchronousWrites = false };
        var document = new DocumentWriter(response, SampleDocuments.Properties("Async", "en"));
        document.BeginPage(200, 100).DrawText(document.Root.AddChild(StructureType.Paragraph), 10, 20, 12, Black, Shape("Text"));
        await document.FlushAsync(TestContext.Current.CancellationToken);
        await document.FinishAsync(TestContext.Current.CancellationToken);
        Assert.False(response.IsDisposed);

        var synchronous = Write(s =>
        {
            var same = new DocumentWriter(s, SampleDocuments.Properties("Async", "en"));
            same.BeginPage(200, 100).DrawText(same.Root.AddChild(StructureType.Paragraph), 10, 20, 12, Black, Shape("Text"));
            same.Finish();
        });
        Assert.Equal(synchronous, response.Written.ToArray());
    }

    [Fact]
    public async Task Can_be_cancelled()
    {
        var document = new DocumentWriter(new MemoryStream(), SampleDocuments.Properties("Cancelled", "en"));
        document.BeginPage(200, 100);

        // The error is in the task, as callers that start several tasks at once expect.
        var task = document.FinishAsync(new CancellationToken(canceled: true));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.True(task.IsCanceled);
    }

    [Fact]
    public void Checks_the_document_before_anything_is_written()
    {
        var stream = new MemoryStream();

        Assert.Throws<DocumentException>(() => new DocumentWriter(stream, SampleDocuments.Properties("", "en")));
        Assert.Contains("no pages", Assert.Throws<DocumentException>(new DocumentWriter(stream, SampleDocuments.Properties("A", "en")).Finish).Message);
        Assert.Equal(0, stream.Length);
    }

    [Fact]
    public void Refuses_misuse_with_a_clear_message()
    {
        var document = new DocumentWriter(new MemoryStream(), SampleDocuments.Properties("A", "en"));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.BeginPage(2.9, 100));
        document.BeginPage(3, 3);
        Assert.Throws<ArgumentOutOfRangeException>(() => document.BeginPage(100, 14401));
        var first = document.BeginPage(200, 100);
        var paragraph = document.Root.AddChild(StructureType.Paragraph);
        Assert.Throws<ArgumentException>(() => first.DrawText(document.Root, 0, 0, 12, Black, Shape("a")));
        document.BeginPage(200, 100);
        Assert.Contains("page", Assert.Throws<InvalidOperationException>(() => first.DrawText(paragraph, 0, 0, 12, Black, Shape("a"))).Message);
        document.Finish();
        Assert.Throws<InvalidOperationException>(document.Finish);
        Assert.Throws<InvalidOperationException>(() => document.BeginPage(200, 100));
    }

    [Fact]
    public void Refuses_an_element_of_another_document()
    {
        var other = new DocumentWriter(new MemoryStream(), SampleDocuments.Properties("B", "en")).Root.AddChild(StructureType.Paragraph);
        var page = new DocumentWriter(new MemoryStream(), SampleDocuments.Properties("A", "en")).BeginPage(200, 100);

        Assert.Contains("another document", Assert.Throws<ArgumentException>(() => page.DrawText(other, 10, 20, 12, Black, Shape("a"))).Message);
    }

    [Theory, InlineData(double.NaN, 20, 12), InlineData(10, double.PositiveInfinity, 12), InlineData(10, 20, 0), InlineData(10, 20, -1), InlineData(10, 20, double.NaN)]
    public void A_refused_drawing_leaves_no_trace(double x, double y, double size)
    {
        Assert.Equal(Write(stream => WriteWith(stream, _ => { })), Write(stream => WriteWith(stream, page =>
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => page.DrawDecorationText(x, y, size, Black, SampleDocuments.Shape(DefaultFonts.Bold, "a", "en")[0]));
            if (size != 12) return;
            Assert.Throws<ArgumentOutOfRangeException>(() => page.FillDecoration(x, y, 10, 10, Black));
            Assert.Throws<ArgumentOutOfRangeException>(() => page.FillDecoration(10, 10, x, y, Black));
        })));

        static void WriteWith(Stream stream, Action<PageCanvas> attempt)
        {
            var document = new DocumentWriter(stream, SampleDocuments.Properties("A", "en"));
            var page = document.BeginPage(200, 100);
            attempt(page);
            page.DrawText(document.Root.AddChild(StructureType.Paragraph), 10, 20, 12, Black, Shape("Text"));
            document.Finish();
        }
    }

    [Fact]
    public void A_damaged_glyph_is_reported_when_it_is_drawn_and_not_only_at_the_end()
    {
        var data = TestFonts.NotoRegular;
        var (loca, b) = (TestFonts.Table(data, "loca").Offset, FontFace.Load(data).GetGlyph('b'));
        data.AsSpan(loca + 4 * (b + 1), 4).Fill(0xFF);
        var document = new DocumentWriter(new MemoryStream(), SampleDocuments.Properties("A", "en"));
        var (page, run) = (document.BeginPage(200, 100), SampleDocuments.Shape(FontFace.Load(data), "abc", "en")[0]);

        var error = Assert.Throws<FontException>(() => page.DrawText(document.Root.AddChild(StructureType.Paragraph), 10, 20, 12, Black, run));

        Assert.Contains("'Noto Sans'", error.Message);
    }

    private static Core.Text.ShapedRun Shape(string text) => Assert.Single(SampleDocuments.Shape(DefaultFonts.Regular, text, "en"));

    private static byte[] Write(Action<Stream> write)
    {
        var stream = new MemoryStream();
        write(stream);
        return stream.ToArray();
    }

    /// <summary>Behaves like the body of an HTTP response.</summary>
    private sealed class WriteOnlyStream : Stream
    {
        public MemoryStream Written { get; } = new();
        public bool IsDisposed { get; private set; }
        public bool AllowsSynchronousWrites { get; init; } = true;
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { if (!AllowsSynchronousWrites) throw new InvalidOperationException("Synchronous operations are disallowed."); }
        public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (!AllowsSynchronousWrites) throw new InvalidOperationException("Synchronous operations are disallowed.");
            Written.Write(buffer);
        }
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Written.Write(buffer.Span);
            return ValueTask.CompletedTask;
        }
        protected override void Dispose(bool disposing) => IsDisposed = true;
    }
}
