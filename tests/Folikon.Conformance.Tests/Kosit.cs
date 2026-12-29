using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Folikon.Conformance.Tests;

/// <summary>What the validator of KoSIT says about a file.</summary>
/// <param name="File">The name of the file.</param>
/// <param name="IsAccepted">Whether an authority should take it.</param>
/// <param name="Codes">The rules that it mentions, each once, in alphabetical order. Rules for warnings are among them.</param>
/// <param name="Messages">The same in its own words.</param>
internal sealed record KositResult(string File, bool IsAccepted, IReadOnlyList<string> Codes, IReadOnlyList<string> Messages);

/// <summary>Runs the validator of KoSIT, the office that publishes XRechnung. The invoice portal of the German federation uses the same one.</summary>
internal static class Kosit
{
    private const string Program = "https://github.com/itplr-kosit/validator/releases/download/v1.6.3/validator-1.6.3-standalone.jar",
        ProgramSha256 = "799e64befca97d4080e03608c80b85dd5a5ecc5f4ae4f35d1116ec2855b9a7c9",
        Rules = "https://github.com/itplr-kosit/validator-configuration-xrechnung/releases/download/v2026-08-31/xrechnung-3.0.2-validator-configuration-2026-08-31.zip",
        RulesSha256 = "2530cd107c414511c5d0462ec10f886910395abfca820db82e83d70bf01221a8";

    /// <summary>
    /// These two rules count the documents of an invoice wrongly, and the validator only mentions them:
    /// https://github.com/ConnectingEurope/eInvoicing-EN16931/issues/508.
    /// </summary>
    public static readonly string[] KnownRemarks = ["CII-SR-475", "CII-SR-476"];

    private static readonly XNamespace Report = "http://www.xoev.de/de/validator/varl/1", Svrl = "http://purl.oclc.org/dsdl/svrl";

    private static readonly Lazy<Task<string[]>> Files = new(() => Task.WhenAll(JavaTool.DownloadAsync(Program, ProgramSha256), JavaTool.DownloadAsync(Rules, RulesSha256)));

    /// <summary>The codes that a rule of the European standard allows in this validator.</summary>
    /// <param name="rule">The rule, such as "BR-CL-14" for countries.</param>
    /// <param name="ct">Stops waiting.</param>
    public static async Task<IReadOnlySet<string>> GetCodesAsync(string rule, CancellationToken ct)
    {
        using var rules = await ZipFile.OpenReadAsync((await Files.Value.WaitAsync(ct))[1], ct);
        await using var file = await rules.GetEntry("resources/cii/16b/xsl/EN16931-CII-validation.xsl")!.OpenAsync(ct);
        var test = XDocument.Load(file).Descendants(Svrl + "failed-assert").First(e => e.Attribute("id")?.Value == rule).Elements().First(e => e.Attribute("name")?.Value == "test").Value;
        // The longest text is the list. Others in the same rule are only separators.
        return Regex.Matches(test, "'([^']*)'").Select(m => m.Groups[1].Value).MaxBy(t => t.Length)!.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
    }

    /// <summary>Checks all XML files of a folder in one run, because starting takes longer than checking a file.</summary>
    public static async Task<IReadOnlyList<KositResult>> ValidateAsync(string folder, CancellationToken ct)
    {
        var files = await Files.Value.WaitAsync(ct);
        // Unpacked each time, so that nobody works with rules that something has changed.
        var (rules, reports) = (TestDirectory.Create(), TestDirectory.Create());
        await ZipFile.ExtractToDirectoryAsync(files[1], rules, ct);

        var (output, log) = await JavaTool.RunAsync(files[0], "-jar {jar} -s {rules}/scenarios.xml -r {rules} -o {reports} {data}",
            [new("data", folder), new("rules", rules, IsCopied: true), new("reports", reports, IsWritten: true)], ct);

        return [.. Directory.GetFiles(folder).Order(StringComparer.Ordinal).Select(f => Read(Path.GetFileName(f)))];

        KositResult Read(string name)
        {
            var path = Path.Combine(reports, Path.GetFileNameWithoutExtension(name) + "-report.xml");
            if (!File.Exists(path)) throw JavaTool.NoReport($"The validator of KoSIT ({name})", output, log);
            var report = XElement.Load(path);
            var messages = report.Descendants(Report + "message").ToList();
            return new(name, report.Descendants(Report + "accept").Any(), [.. messages.Select(m => m.Attribute("code")!.Value).Distinct().Order(StringComparer.Ordinal)], [.. messages.Select(m => m.Value.Trim()).Distinct()]);
        }
    }
}
