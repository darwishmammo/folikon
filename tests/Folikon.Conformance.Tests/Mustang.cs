using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Folikon.Conformance.Tests;

/// <summary>What Mustang says about a file.</summary>
/// <param name="File">The name of the file.</param>
/// <param name="IsValid">Whether it conforms.</param>
/// <param name="Errors">What is wrong, starting with the number of the rule if it has one.</param>
/// <param name="Warnings">What is unusual.</param>
/// <param name="BreaksSchema">True if the XML does not even have the right form. Rules are not applied then.</param>
internal sealed record MustangResult(string File, bool IsValid, IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings, bool BreaksSchema);

/// <summary>Runs Mustang, which checks invoices by the official rules.</summary>
internal static partial class Mustang
{
    private const string Version = "2.27.0", Sha256 = "731ec37f62048202ca28b0d05c4e66ec96363acd547ae0c39fec1d979a83bb70";
    private const string FrenchRules = "xslt/XP_Z12_014/BR-FR-Flux2-Schematron-CII_V1.4.04.xslt";
    private const string SchemaError = "18";

    private static readonly Lazy<Task<string>> Jar = new(() => JavaTool.DownloadAsync($"https://github.com/ZUGFeRD/mustangproject/releases/download/core-{Version}/Mustang-CLI-{Version}.jar", Sha256));

    /// <summary>Checks all files of a folder, XML and PDF. This is done in one run, because starting takes much longer than checking a file.</summary>
    public static async Task<IReadOnlyList<MustangResult>> ValidateAsync(string folder, CancellationToken ct)
    {
        var (output, log) = await JavaTool.RunAsync(await Jar.Value.WaitAsync(ct), "-jar {jar} --disable-file-logging --action validateExpectValid --no-notices -d {data}", [new("data", folder)], ct);
        // The log has everything about a file first, and then its name.
        var results = new List<MustangResult>();
        var start = 0;
        foreach (Match file in FileName().Matches(log))
        {
            var part = log[start..file.Index];
            start = file.Index;
            var findings = Finding().Matches(part).Select(m => (Kind: m.Groups["kind"].Value, Type: m.Groups["type"].Value, Text: m.Groups["text"].Value.Trim())).ToList();
            results.Add(new(file.Groups["name"].Value, file.Groups["result"].Value == "valid", Texts(k => k is not ("Warning" or "Notice")), Texts(k => k == "Warning"), findings.Exists(f => f.Type == SchemaError)));

            List<string> Texts(Func<string, bool> isWanted) => [.. findings.Where(f => isWanted(f.Kind)).Select(f => f.Text).Distinct()];
        }
        var expected = Directory.GetFiles(folder).Select(Path.GetFileName).Order();
        return results.Select(r => r.File).Order().SequenceEqual(expected) ? results : throw JavaTool.NoReport("Mustang", output, log);
    }

    /// <summary>
    /// The additional rules for invoices between French companies that each XML file of a folder breaks. Mustang itself does not
    /// apply them to this profile.
    /// </summary>
    public static async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> FindFrenchErrorsAsync(string folder, CancellationToken ct)
    {
        XNamespace svrl = "http://purl.oclc.org/dsdl/svrl";
        // The reports of all files are written next to each other.
        var reports = Directory.CreateDirectory(folder + "-reports").FullName;
        var (output, log) = await JavaTool.RunAsync(await Jar.Value.WaitAsync(ct), $"-cp {{jar}} net.sf.saxon.Transform -s:{{data}} -o:{{reports}} -xsl:jar:{{jarUri}}!/{FrenchRules}",
            [new("data", folder), new("reports", reports, IsWritten: true)], ct);
        var names = Directory.GetFiles(folder).Select(f => Path.GetFileName(f)).ToList();
        if (names.Exists(n => !File.Exists(Path.Combine(reports, n)))) throw JavaTool.NoReport("Mustang", output, log);
        return names.ToDictionary(n => n, n =>
        {
            var report = XElement.Load(Path.Combine(reports, n));
            if (!report.Descendants(svrl + "fired-rule").Any()) throw new InvalidOperationException("No French rule was applied.");
            return (IReadOnlyList<string>)[.. report.Descendants(svrl + "failed-assert").Select(e => $"{e.Attribute("id")?.Value}: {string.Join(' ', e.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))}")];
        });
    }

    [GeneratedRegex(@"Testing file \d+:\s+(?<result>\w+) \((?:[^()\n]*[/\\])?(?<name>[^()/\\\n]+)\)")]
    private static partial Regex FileName();

    [GeneratedRegex(@"^\[main\] \w+ org\.mustangproject\.validator\.ZUGFeRDValidator - (?<kind>\w+) (?<type>\d+): (?<text>.*?)(?=^\[main\]|\z)", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex Finding();
}
