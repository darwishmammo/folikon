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
        output.StartHash();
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
    }

    /// <summary>Hashing needs memory that is not part of .NET, so nobody may start it without a reason or forget to end it.</summary>
    [Fact]
    public void Only_the_file_itself_is_hashed()
    {
        var output = new PdfOutput();
        Assert.Throws<InvalidOperationException>(output.FinishHash);
        output.StartHash();
        output.FinishHash();
        Assert.Throws<InvalidOperationException>(output.FinishHash);
    }

    /// <summary>The usual way to round and to write numbers, but without a string for each of them.</summary>
    [Fact]
    public void Numbers_are_written_like_text()
    {
        var random = new Random(1);
        double[] numbers = [0, -0.0, 0.5, -0.5, 1234.56789, 1e-7, -1e-7, 0.000005, 0.000015, -0.000025, 1e5, 99999.999994, 99999.999996, 2147483647, 2147483648, 3e9, -3e9, 3e9 + 0.5, 1e14, 1.5e17, 1e25, 123456789.123456,
            .. Enumerable.Range(0, 100_000).Select(i => (random.NextDouble() - 0.5) * Math.Pow(10, random.Next(-6, 13))), .. Enumerable.Range(0, 20_000).Select(i => i / 1000.0 + 0.000005 * (i % 3)), .. Enumerable.Range(0, 1000).Select(i => i * 842 / 999.0)];
        foreach (var number in numbers)
        {
            var rounded = Math.Round(number, 5);
            var expected = rounded == 0 ? "0" : rounded.ToString(Math.Abs(rounded) > int.MaxValue ? "0.0####" : "0.#####", CultureInfo.InvariantCulture);
            var written = Write(new PdfReal(number));
            if (written != expected) Assert.Fail($"{number:R} became {written} instead of {expected}.");
        }
        foreach (var number in new[] { 0, 7, -7, long.MaxValue, long.MinValue }) Assert.Equal(number.ToString(CultureInfo.InvariantCulture), Write(new PdfInteger(number)));
    }

    [Fact]
    public void Names_can_have_any_characters()
    {
        Assert.Equal(["/", "/Type", "/a.b-c_d+e", "/#23#20#09", "/#28#29#3C#3E#5B#5D#7B#7D#25", "/#7F#C2#80#F0#9F#98#80", "/" + new string('x', 500)],
            new[] { "", "Type", "a.b-c_d+e", "# \t", "()<>[]{}%", "\u007F\u0080\U0001F600", new string('x', 500) }.Select(n => Write(new PdfName(n))));
        Assert.Equal("[/A 1/B/C(x)<00FF>2 0 R 3 -4 true]", Write(new PdfArray(new PdfName("A"), new PdfInteger(1), new PdfName("B"), new PdfName("C"), PdfString.FromText("x"), PdfString.FromBytes([0, 255]), new PdfReference(2), new PdfReal(3), new PdfInteger(-4), new PdfBoolean(true))));
    }

    [Fact]
    public void Writing_allocates_nothing()
    {
        var value = new PdfDictionary { ["Type"] = new PdfName("Page"), ["Rect"] = new PdfArray(new PdfReal(1.25), new PdfReal(-3), new PdfInteger(7)), ["P"] = new PdfReference(12), ["None"] = PdfNull.Instance };
        var output = new PdfOutput();
        for (var i = 0; i < 2000; i++) value.WriteTo(output);
        output.FlushTo(Stream.Null);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++) value.WriteTo(output);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    /// <summary>Most dictionaries have a few keys, but the pictures of a long document have thousands.</summary>
    [Fact]
    public void Large_dictionaries_find_their_keys_too()
    {
        var dictionary = new PdfDictionary();
        for (var i = 0; i < 100; i++) dictionary[$"K{i}"] = new PdfInteger(i);
        for (var i = 0; i < 100; i += 3) dictionary[$"K{i}"] = new PdfInteger(-i);
        Assert.Equal("<<" + string.Concat(Enumerable.Range(0, 100).Select(i => $"/K{i} {(i % 3 == 0 ? -i : i)}")) + ">>", Write(dictionary));
        Assert.True(dictionary.TryGet("K99", out var last) && Write(last) == "-99" && !dictionary.TryGet("K100", out _));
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
