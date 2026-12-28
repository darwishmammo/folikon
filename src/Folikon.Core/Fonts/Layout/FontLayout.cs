using System.Collections.Concurrent;
using Folikon.Core.Text;

namespace Folikon.Core.Fonts.Layout;

/// <summary>Everything a font says about combining its glyphs. Shared by threads; only remembers what it looked up.</summary>
internal sealed class FontLayout(FontFace font)
{
    private static readonly string[] SubstitutionFeatures = ["ltra", "ltrm", "ccmp", "locl", "rlig", "calt", "clig", "liga", "rclt"];
    private static readonly string[] PositionFeatures = ["kern", "mark", "mkmk"];

    private readonly ConcurrentDictionary<(TextScript, string?), int[]> _substitutionLookups = new();
    private readonly ConcurrentDictionary<(TextScript, string?), int[]> _positionLookups = new();
    private readonly ConcurrentDictionary<(TextScript, string?), bool> _hasNewKerning = new();

    public GlyphDefinitions Definitions { get; } = new(font);
    public LayoutTable? Substitutions { get; } = LayoutTable.Substitutions(font);
    public LayoutTable? Positions { get; } = LayoutTable.Positions(font);
    public KerningTable? OldKerning { get; } = KerningTable.Load(font);

    public void Substitute(GlyphBuffer buffer, TextScript script, string language)
    {
        if (Substitutions is not { } table) return;
        var lookups = _substitutionLookups.GetOrAdd((script, LanguageTag(language)),
            static (key, table) => table.FindLookups(ScriptTag(key.Item1), key.Item2, SubstitutionFeatures), table);
        new Substitution(table, Definitions, buffer).Run(lookups);
    }

    public void Position(GlyphBuffer buffer, TextScript script, string language)
    {
        for (var i = 0; i < buffer.Count; i++)
        {
            var advance = font.GetAdvance(buffer[i].Glyph);
            buffer[i].AdvanceX = buffer[i].IsNarrowSpace ? advance / 2 : advance;
        }
        if (Positions is { } table)
        {
            var lookups = _positionLookups.GetOrAdd((script, LanguageTag(language)),
                static (key, table) => table.FindLookups(ScriptTag(key.Item1), key.Item2, PositionFeatures), table);
            new Positioning(table, Definitions, buffer).Run(lookups);
        }
        // Fonts with both kinds of kerning mean the newer one.
        if (OldKerning is { } kerning && !HasNewKerning(script, language)) kerning.Apply(buffer);
        Positioning.Finish(buffer);
    }

    private bool HasNewKerning(TextScript script, string language) => Positions is { } table
        && _hasNewKerning.GetOrAdd((script, LanguageTag(language)), static (key, table) => table.HasFeature(ScriptTag(key.Item1), key.Item2, "kern"), table);

    private static string ScriptTag(TextScript script) => script switch
    {
        TextScript.Latin => "latn",
        TextScript.Greek => "grek",
        TextScript.Cyrillic => "cyrl",
        _ => "DFLT",
    };

    /// <summary>OpenType's own language codes, for languages that fonts may treat differently.</summary>
    private static string? LanguageTag(string language)
    {
        Span<char> code = stackalloc char[2];
        var end = language.AsSpan().IndexOfAny('-', '_');
        if ((end < 0 ? language.Length : end) != code.Length) return null;
        language.AsSpan(0, code.Length).ToLowerInvariant(code);
        return code switch
        {
            "bg" => "BGR ", "ca" => "CAT ", "cs" => "CSY ", "da" => "DAN ", "de" => "DEU ", "el" => "ELL ", "en" => "ENG ",
            "es" => "ESP ", "et" => "ETI ", "fi" => "FIN ", "fr" => "FRA ", "ga" => "IRI ", "hr" => "HRV ", "hu" => "HUN ",
            "is" => "ISL ", "it" => "ITA ", "lt" => "LTH ", "lv" => "LVI ", "mk" => "MKD ", "mt" => "MTS ", "nb" => "NOR ",
            "nl" => "NLD ", "nn" => "NYN ", "no" => "NOR ", "pl" => "PLK ", "pt" => "PTG ", "ro" => "ROM ", "sk" => "SKY ",
            "sl" => "SLV ", "sr" => "SRB ", "sv" => "SVE ", "tr" => "TRK ", "uk" => "UKR ",
            _ => null,
        };
    }
}
