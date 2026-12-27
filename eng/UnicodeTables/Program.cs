// Generates src/Folikon.Core/Text/UnicodeData.g.cs from the Unicode Character Database.
//   dotnet run --project eng/UnicodeTables -- <output file> [folder with the data files]
// Without a folder the files are downloaded. The generated file is committed, so normal builds need neither.
using System.Globalization;
using System.Text;

const string version = "17.0.0";
var output = args[0];
var folder = args.Length > 1 ? args[1] : null;
using var http = new HttpClient();

string[] Lines(string file) => (folder is not null
    ? File.ReadAllText(Path.Combine(folder, file))
    : http.GetStringAsync($"https://www.unicode.org/Public/{version}/ucd/{file}").GetAwaiter().GetResult()).Split('\n');

static int Hex(string text) => int.Parse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

// Property files: "0041..005A    ; Latin # comment"
List<(int Start, int End, string Value)> Ranges(string file) =>
    [.. from line in Lines(file)
        let fields = line.Split('#')[0].Split(';')
        where fields.Length >= 2
        let range = fields[0].Trim().Split("..")
        select (Hex(range[0]), Hex(range[^1]), fields[1].Trim())];

static List<(int Start, int End, int Value)> Merge(IEnumerable<(int Start, int End, int Value)> ranges)
{
    var merged = new List<(int Start, int End, int Value)>();
    foreach (var range in ranges.OrderBy(r => r.Start))
    {
        if (merged.Count > 0 && merged[^1].End + 1 == range.Start && merged[^1].Value == range.Value)
            merged[^1] = merged[^1] with { End = range.End };
        else merged.Add(range);
    }
    return merged;
}

// The numbers match the TextScript enum. Inherited characters (accents) count as Common.
var scriptNumbers = new Dictionary<string, int> { ["Common"] = 0, ["Inherited"] = 0, ["Latin"] = 1, ["Greek"] = 2, ["Cyrillic"] = 3 };
var scripts = Merge(Ranges("Scripts.txt").Where(r => scriptNumbers.ContainsKey(r.Value)).Select(r => (r.Start, r.End, scriptNumbers[r.Value])));
var ignorable = Merge(Ranges("DerivedCoreProperties.txt").Where(r => r.Value == "Default_Ignorable_Code_Point").Select(r => (r.Start, r.End, 0)));

bool IsSupported(int codePoint) => scripts.Any(s => s.Start <= codePoint && codePoint <= s.End);

var characters = Lines("UnicodeData.txt").Where(l => l.Length > 0).Select(l => l.Split(';'))
    .Select(f => (CodePoint: Hex(f[0]), Class: int.Parse(f[3], CultureInfo.InvariantCulture), Decomposition: f[5]))
    .Where(c => IsSupported(c.CodePoint)).ToList();
var classes = characters.Where(c => c.Class != 0).ToDictionary(c => c.CodePoint, c => c.Class);

// Canonical decompositions only; compatibility ones start with "<".
var decompositions = characters.Where(c => c.Decomposition.Length > 0 && c.Decomposition[0] != '<')
    .Select(c => (c.CodePoint, Parts: c.Decomposition.Split(' ').Select(Hex).ToArray())).ToList();
// Never recomposed: single-character mappings, and sequences that begin with an accent.
var compositions = decompositions.Where(d => d.Parts.Length == 2 && !classes.ContainsKey(d.Parts[0]) && !classes.ContainsKey(d.CodePoint))
    .OrderBy(d => d.Parts[0]).ThenBy(d => d.Parts[1]).ToList();

// Line breaking (UAX #14). The numbers match the LineBreaker.Class enum. AL comes first: characters without a row have it.
string[] breakClasses =
[
    "AL", "AK", "AP", "AS", "B2", "BA", "BB", "BK", "CB", "CL", "CM", "CP", "CR", "EB", "EM", "EX", "GL", "H2", "H3", "HH", "HL", "HY", "ID", "IN", "IS",
    "JL", "JT", "JV", "LF", "NL", "NS", "NU", "OP", "PO", "PR", "QU", "RI", "SP", "SY", "VF", "VI", "WJ", "ZW", "ZWJ",
];
const int isEastAsian = 0x100, isInitialQuote = 0x200, isFinalQuote = 0x400, isUnassignedPictograph = 0x800;

// One value for each code point. Files name defaults for unassigned ones in lines such as "# @missing: 3400..4DBF; ID".
string[] ReadAll(string file, string standard)
{
    var values = Enumerable.Repeat(standard, 0x110000).ToArray();
    var defaults = Lines(file).Where(l => l.StartsWith("# @missing: ", StringComparison.Ordinal)).Select(l => l["# @missing: ".Length..].Split(';'))
        .Select(f => (Range: f[0].Trim().Split(".."), Value: f[1].Trim())).Select(f => (Hex(f.Range[0]), Hex(f.Range[^1]), Value: f.Value switch { "Unknown" => "XX", "Neutral" => "N", _ => f.Value }));
    foreach (var (start, end, value) in defaults.Concat(Ranges(file))) Array.Fill(values, value, start, end - start + 1);
    return values;
}
var categories = Enumerable.Repeat("Cn", 0x110000).ToArray();
var rangeStart = 0;
foreach (var f in Lines("UnicodeData.txt").Where(l => l.Length > 0).Select(l => l.Split(';')))
{
    var codePoint = Hex(f[0]);
    if (f[1].EndsWith("First>", StringComparison.Ordinal)) rangeStart = codePoint;
    var start = f[1].EndsWith("Last>", StringComparison.Ordinal) ? rangeStart : codePoint;
    Array.Fill(categories, f[2], start, codePoint - start + 1);
}
var widths = ReadAll("EastAsianWidth.txt", "N");
var pictographs = new bool[0x110000];
foreach (var (start, end, _) in Ranges("emoji/emoji-data.txt").Where(r => r.Value == "Extended_Pictographic")) Array.Fill(pictographs, true, start, end - start + 1);
var lineBreaks = Merge(ReadAll("LineBreak.txt", "XX").Select((name, codePoint) =>
{
    var category = categories[codePoint];
    var resolved = name switch
    {
        "AI" or "SG" or "XX" => "AL",
        "SA" => category is "Mn" or "Mc" ? "CM" : "AL",
        "CJ" => "NS",
        _ => name,
    };
    var number = Array.IndexOf(breakClasses, resolved);
    if (number < 0) throw new InvalidOperationException($"Unknown line breaking class {name}.");
    if (widths[codePoint] is "F" or "W" or "H") number |= isEastAsian;
    if (resolved == "QU" && category == "Pi") number |= isInitialQuote;
    if (resolved == "QU" && category == "Pf") number |= isFinalQuote;
    if (pictographs[codePoint] && category == "Cn") number |= isUnassignedPictograph;
    return (codePoint, codePoint, number);
}).Where(r => r.number != 0));

var code = new StringBuilder($"""
    // <auto-generated>
    // Generated by eng/UnicodeTables from Unicode {version}. Do not edit.
    // Unicode data files: Copyright (c) 1991-2025 Unicode, Inc. See https://www.unicode.org/terms_of_use.html
    // </auto-generated>
    namespace Folikon.Core.Text;

    /// <summary>The parts of the Unicode Character Database needed for Latin, Greek and Cyrillic text.</summary>
    internal static class UnicodeData
    {"{"}

    """);

void Table(string name, string summary, IEnumerable<int[]> rows)
{
    code.Append($"    /// <summary>{summary}</summary>\n    public static ReadOnlySpan<int> {name} =>\n    [\n");
    foreach (var line in rows.Select(r => string.Join(",", r.Select(v => v < 10 ? $"{v}" : $"0x{v:X}"))).Chunk(8))
        code.Append("        ").Append(string.Join(", ", line)).Append(",\n");
    code.Append("    ];\n\n");
}

Table("Scripts", "Start, end, TextScript number. Everything else is unsupported.", scripts.Select(r => new[] { r.Start, r.End, r.Value }));
Table("Ignorable", "Start, end of characters that are invisible by default.", ignorable.Select(r => new[] { r.Start, r.End }));
Table("CombiningClasses", "Start, end, canonical combining class where it is not zero.",
    Merge(classes.Select(c => (c.Key, c.Key, c.Value))).Select(r => new[] { r.Start, r.End, r.Value }));
Table("Compositions", "First character, second character, composed character.", compositions.Select(d => new[] { d.Parts[0], d.Parts[1], d.CodePoint }));
Table("Decompositions", "Character, first part, second part or 0.", decompositions.Select(d => new[] { d.CodePoint, d.Parts[0], d.Parts.Length > 1 ? d.Parts[1] : 0 }));
Table("LineBreaks", "Start, end, LineBreaker.Class number and flags where they are not zero.", lineBreaks.Select(r => new[] { r.Start, r.End, r.Value }));
code.Length--;
code.Append("}\n");
File.WriteAllText(output, code.ToString().ReplaceLineEndings("\n"));
Console.WriteLine($"{scripts.Count} script ranges, {classes.Count} combining characters, {compositions.Count} compositions, {decompositions.Count} decompositions, {lineBreaks.Count} line break ranges");
