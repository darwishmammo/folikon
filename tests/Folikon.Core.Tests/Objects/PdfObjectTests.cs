using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Folikon.Core.Objects;

namespace Folikon.Core.Tests.Objects;

public class PdfObjectTests
{
    public static TheoryData<string, string> Serialised => new()
    {
        { "real 0.5", "0.5" },
        { "real 100", "100" },
        { "real 1234.56789", "1234.56789" },
        { "real 1e-7", "0" },
        { "real -0.0", "0" },
        // Without a point it would be an integer, and PDF/A allows only 32 bits for them.
        { "real 2147483647", "2147483647" },
        { "real 3e9", "3000000000.0" },
        { "precise -3e9", "-3000000000.0" },
        { "name", "/A#20B#23#2F#C3#A9" },
        { "text ascii", @"(a\(b\)\\)" },
        { "text line break", @"(a\r\n)" },
        { "text accent", "<FEFF00E9>" },
        { "bytes", "<01FF>" },
        { "array", "[1/X 3 0 R]" },
        { "dictionary", "<</Type/Page/Count 1>>" },
        { "simple values", "[true false null -7 2(x)<</A[]>>]" },
        { "stream", "<</K/V/Length 3>>\nstream\nabc\nendstream" },
    };

    private static PdfObject Create(string name) => name switch
    {
        "real 0.5" => new PdfReal(0.5),
        "real 100" => new PdfReal(100),
        "real 1234.56789" => new PdfReal(1234.56789),
        "real 1e-7" => new PdfReal(1e-7),
        "real -0.0" => new PdfReal(-0.0),
        "real 2147483647" => new PdfReal(2147483647),
        "real 3e9" => new PdfReal(3e9),
        "precise -3e9" => new PdfPrecise(-3e9),
        "name" => new PdfName("A B#/é"),
        "text ascii" => PdfString.FromText("a(b)\\"),
        "text line break" => PdfString.FromText("a\r\n"),
        "text accent" => PdfString.FromText("é"),
        "bytes" => PdfString.FromBytes([1, 255]),
        "array" => new PdfArray(new PdfInteger(1), new PdfName("X"), new PdfReference(3)),
        "dictionary" => new PdfDictionary { ["Type"] = new PdfName("Page"), ["Count"] = new PdfInteger(1) },
        "simple values" => new PdfArray(new PdfBoolean(true), new PdfBoolean(false), PdfNull.Instance, new PdfInteger(-7),
            new PdfReal(2), PdfString.FromText("x"), new PdfDictionary { ["A"] = new PdfArray() }),
        "stream" => new PdfStream(new PdfDictionary { ["K"] = new PdfName("V") }, "abc"u8.ToArray()),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    [Theory, MemberData(nameof(Serialised))]
    public void Writes_pdf_syntax_whatever_the_culture(string name, string expected)
    {
        var before = CultureInfo.CurrentCulture;
        // Built by hand so that the test also runs without culture data (Alpine).
        CultureInfo.CurrentCulture = new CultureInfo("")
        {
            NumberFormat = new NumberFormatInfo { NumberDecimalSeparator = ",", NegativeSign = "−" },
        };
        try
        {
            Assert.Equal(expected, Write(Create(name)));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Theory, InlineData(double.NaN), InlineData(double.PositiveInfinity), InlineData(double.NegativeInfinity)]
    public void Refuses_numbers_pdf_cannot_express(double value) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new PdfReal(value));

    /// <summary>Some characters take two places, and half of one is no text.</summary>
    [Fact]
    public void Text_is_never_cut_inside_a_character() =>
        Assert.Equal(["ab", "a…", "ab\U0001F600"], new[] { ("ab", 2), ("a\U0001F600", 2), ("ab\U0001F600", 4) }.Select(t => PdfString.Shorten(t.Item1, t.Item2)));

    [Fact]
    public void Setting_a_key_again_replaces_the_value_in_place()
    {
        var dictionary = new PdfDictionary { ["A"] = new PdfInteger(1), ["B"] = new PdfInteger(2) };
        dictionary["A"] = new PdfInteger(3);
        Assert.Equal("<</A 3/B 2>>", Write(dictionary));
    }

    [Fact]
    public async Task Output_counts_and_hashes_everything_across_flushes()
    {
        var output = new PdfOutput();
        var stream = new MemoryStream();
        output.WriteAscii("abc");
        output.FlushTo(stream);
        Assert.Equal((3, 0), (output.Position, output.BufferedBytes));
        output.WriteAscii("de");
        Assert.Equal((5, 2), (output.Position, output.BufferedBytes));
        Assert.Equal(SHA256.HashData("abcde"u8), output.FinishHash());
        output.WriteAscii("f");
        await output.FlushToAsync(stream, TestContext.Current.CancellationToken);

        Assert.Equal("abcdef", Encoding.ASCII.GetString(stream.ToArray()));
        Assert.Equal(SHA256.HashData("abcdef"u8), output.FinishHash());
    }

    private static string Write(PdfObject value)
    {
        var output = new PdfOutput();
        var stream = new MemoryStream();
        value.WriteTo(output);
        output.FlushTo(stream);
        return Encoding.Latin1.GetString(stream.ToArray());
    }
}
