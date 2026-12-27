using System.Text;
using Folikon.Core.Files;
using Folikon.Core.Objects;
using UglyToad.PdfPig.Tokens;

namespace Folikon.Core.Tests.Files;

public class PdfFileWriterTests
{
    [Fact]
    public void Starts_with_header_and_binary_marker()
    {
        var file = WriteFile();

        Assert.Equal("%PDF-1.7\n%", Encoding.ASCII.GetString(file, 0, 10));
        Assert.All(file[10..14], b => Assert.True(b > 127));
        Assert.Equal((byte)'\n', file[14]);
        Assert.EndsWith("%%EOF\n", Encoding.Latin1.GetString(file));
    }

    [Fact]
    public void Can_be_read_by_another_library()
    {
        using var pdf = UglyToad.PdfPig.PdfDocument.Open(WriteFile());

        Assert.Equal(1, pdf.NumberOfPages);
        Assert.Equal("Test", pdf.Information.Title);
        var page = pdf.GetPage(1);
        Assert.Equal((595, 842), (page.Width, page.Height));
        Assert.Equal("0 0 10 10 re", page.Operations.First().ToString());
        // The last of 450 dictionaries is in the third object stream; the page points at it.
        var last = (IndirectReferenceToken)page.Dictionary.Data["Last"];
        var dictionary = (DictionaryToken)pdf.Structure.GetObject(last.Data).Data;
        Assert.Equal(449, ((NumericToken)dictionary.Data["Index"]).Int);
    }

    [Fact]
    public void Same_objects_give_identical_bytes_and_a_change_gives_a_new_id()
    {
        var first = WriteFile();

        Assert.Equal(first, WriteFile());
        Assert.NotEqual(FileId(first), FileId(WriteFile(title: "Other")));
    }

    [Fact]
    public void Writing_an_object_twice_throws()
    {
        var writer = new PdfFileWriter(new PdfOutput());
        writer.Reserve();
        var second = writer.Add(new PdfInteger(1));

        var error = Assert.Throws<InvalidOperationException>(() => writer.Write(second, new PdfInteger(2)));
        Assert.Contains("2", error.Message);
    }

    [Fact]
    public void Finish_names_reserved_objects_never_written()
    {
        var writer = new PdfFileWriter(new PdfOutput());
        var catalog = writer.Add(new PdfDictionary());
        writer.Reserve();
        writer.Reserve();

        var error = Assert.Throws<InvalidOperationException>(() => writer.Finish(catalog, catalog));
        Assert.Contains("2, 3", error.Message);
    }

    private static byte[] WriteFile(string title = "Test")
    {
        var output = new PdfOutput();
        var writer = new PdfFileWriter(output);
        var pages = writer.Reserve();
        var page = writer.Reserve();
        var content = writer.AddCompressed(new PdfDictionary(), "0 0 10 10 re f"u8.ToArray());
        PdfReference last = null!;
        for (var i = 0; i < 450; i++)
            last = writer.Add(new PdfDictionary { ["Index"] = new PdfInteger(i) });
        writer.Write(page, new PdfDictionary
        {
            ["Type"] = new PdfName("Page"),
            ["Parent"] = pages,
            ["MediaBox"] = new PdfArray(new PdfInteger(0), new PdfInteger(0), new PdfInteger(595), new PdfInteger(842)),
            ["Contents"] = content,
            ["Last"] = last,
        });
        writer.Write(pages, new PdfDictionary { ["Type"] = new PdfName("Pages"), ["Kids"] = new PdfArray(page), ["Count"] = new PdfInteger(1) });
        var catalog = writer.Add(new PdfDictionary { ["Type"] = new PdfName("Catalog"), ["Pages"] = pages });
        var info = writer.Add(new PdfDictionary { ["Title"] = PdfString.FromText(title) });
        writer.Finish(catalog, info);

        var stream = new MemoryStream();
        output.FlushTo(stream);
        return stream.ToArray();
    }

    private static string FileId(byte[] file)
    {
        var text = Encoding.Latin1.GetString(file);
        var start = text.LastIndexOf("/ID[", StringComparison.Ordinal);
        Assert.True(start > 0, "The file has no ID.");
        return text[start..text.IndexOf(']', start)];
    }
}
