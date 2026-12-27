using System.Runtime.InteropServices;
using Folikon.Core.Fonts;
using Folikon.Core.Tests.Fonts;
using Folikon.Core.Text;
using Folikon.Tests.Shared;
using HarfBuzzSharp;

namespace Folikon.Core.Tests.Text;

/// <summary>Shapes text with HarfBuzz, the library browsers use, so that Folikon's shaper can be compared with it.</summary>
internal sealed class HarfBuzzOracle : IDisposable
{
    private readonly GCHandle _pin;
    private readonly Blob _blob;
    private readonly Face _face;
    private readonly Font _font;

    public HarfBuzzOracle(string file) : this(file, TestFonts.Read(file)) { }

    public HarfBuzzOracle(string name, byte[] data)
    {
        _pin = GCHandle.Alloc(data, GCHandleType.Pinned);
        _blob = new Blob(_pin.AddrOfPinnedObject(), data.Length, MemoryMode.ReadOnly);
        _face = new Face(_blob, 0);
        _font = new Font(_face);
        _font.SetScale(_face.UnitsPerEm, _face.UnitsPerEm);
        _font.SetFunctionsOpenType();
        Name = name;
        Folikon = FontFace.Load(data);
    }

    public string Name { get; }

    public FontFace Folikon { get; }

    public static IEnumerable<HarfBuzzOracle> AllFonts() =>
        TestFonts.DefaultFaces.Select(f => f.Name).Append("SourceSans3-Regular.otf").Select(name => new HarfBuzzOracle(name));

    public List<ShapedGlyph> Shape(string text, string language)
    {
        using var buffer = new HarfBuzzSharp.Buffer();
        buffer.AddUtf16(text);
        buffer.GuessSegmentProperties();
        buffer.Language = new Language(language);
        buffer.Flags = BufferFlags.RemoveDefaultIgnorables;
        _font.Shape(buffer);
        return [.. buffer.GlyphInfos.Zip(buffer.GlyphPositions, (info, position) =>
            new ShapedGlyph((ushort)info.Codepoint, (int)info.Cluster, position.XAdvance, position.XOffset, position.YOffset))];
    }

    public void Dispose()
    {
        _font.Dispose();
        _face.Dispose();
        _blob.Dispose();
        _pin.Free();
    }

    /// <summary>All sample sentences and letters, in lower and upper case, with their language.</summary>
    public static IEnumerable<(string Language, string Text)> SampleTexts() =>
        from sample in EuText.Sentences.Concat(EuText.Letters)
        let language = sample.Key == "common" ? "en" : sample.Key
        from text in new[] { sample.Value, sample.Value.ToUpperInvariant() }
        select (language, text);

    /// <summary>Repeatable nonsense from supported letters and accents, to find rare combinations.</summary>
    public static IEnumerable<(string Language, string Text)> RandomTexts()
    {
        var letters = string.Concat(EuText.Letters.Where(l => l.Key != "common").Select(l => l.Value + l.Value.ToUpperInvariant())) + "ffiifljJ 01-.";
        const string accents = "\u0300\u0301\u0302\u0303\u0304\u0306\u0307\u0308\u0309\u030A\u030B\u030C\u0323\u0327\u0328";
        string[] languages = [.. EuText.Sentences.Keys, "sr", "tr", "ca", "mk"];
        var random = new Random(1);
        for (var i = 0; i < 2000; i++)
        {
            var text = new char[random.Next(1, 13)];
            for (var c = 0; c < text.Length; c++)
                text[c] = random.Next(4) == 0 ? accents[random.Next(accents.Length)] : letters[random.Next(letters.Length)];
            yield return (languages[random.Next(languages.Length)], new string(text));
        }
    }

    /// <summary>Compares every text in every font and reports the first differences.</summary>
    public static void AssertSame(IEnumerable<(string Language, string Text)> texts, Func<ShapedGlyph, object> select, IEnumerable<HarfBuzzOracle>? fonts = null)
    {
        var shaper = new OpenTypeShaper();
        var samples = texts.ToList();
        var differences = new List<string>();
        foreach (var oracle in fonts ?? AllFonts())
        {
            using (oracle)
            {
                foreach (var (language, text) in samples)
                {
                    var expected = oracle.Shape(text, language).Select(select);
                    var actual = shaper.Shape(text, oracle.Folikon, language, TextDirection.LeftToRight).Glyphs.Select(select);
                    if (!expected.SequenceEqual(actual))
                        differences.Add($"{oracle.Name} {language} \"{text}\" [{string.Join(" ", text.Select(c => $"{(int)c:X4}"))}]\n" +
                            $"  HarfBuzz: {string.Join(" ", expected)}\n  Folikon:  {string.Join(" ", actual)}");
                }
            }
        }
        Assert.True(differences.Count == 0, $"{differences.Count} differences, for example:\n{string.Join("\n", differences.Take(4))}");
    }
}
