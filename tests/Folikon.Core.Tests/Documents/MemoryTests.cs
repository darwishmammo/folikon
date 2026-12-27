using System.Diagnostics;
using Folikon.Core.Documents;
using Folikon.Core.Fonts;
using Folikon.Tests.Shared;

namespace Folikon.Core.Tests.Documents;

public class MemoryTests
{
    [Fact]
    public void Long_documents_are_streamed()
    {
        const int pages = 1000, lines = 50, maxBuffered = 1024 * 1024;
        var clock = Stopwatch.StartNew();
        var written = new CountingStream();
        var document = new DocumentWriter(written, SampleDocuments.Properties("Long report", "de"));
        // The lines are shaped once: this test is about memory, and shaping is slow in Debug builds.
        var rows = Enumerable.Range(0, lines).Select(i =>
            Assert.Single(SampleDocuments.Shape(DefaultFonts.Regular, $"Position {i}: Lieferung für März, Größe {i} zu 1.234,{i:D2} €", "de"))).ToList();
        var mostBuffered = 0;
        for (var p = 0; p < pages; p++)
        {
            var page = document.BeginPage(SampleDocuments.PageWidth, SampleDocuments.PageHeight);
            for (var i = 0; i < lines; i++)
            {
                var paragraph = document.Root.AddChild(StructureType.Paragraph);
                page.DrawText(paragraph, 50, 60 + 15 * i, 10, new(0, 0, 0), rows[i]);
            }
            mostBuffered = Math.Max(mostBuffered, document.BufferedBytes);
            document.Flush();
            Assert.Equal(0, document.BufferedBytes);
        }
        var beforeEnd = written.Count;
        document.Finish();

        Assert.InRange(mostBuffered, 1, maxBuffered);
        Assert.True(beforeEnd > written.Count / 2, $"Only {beforeEnd} of {written.Count} bytes were sent before the end.");
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), $"Took {clock.Elapsed}.");
    }

    private sealed class CountingStream : MemoryStream
    {
        public long Count { get; private set; }
        public override void Write(ReadOnlySpan<byte> buffer) => Count += buffer.Length;
    }
}
