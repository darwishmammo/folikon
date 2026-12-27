using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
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

/// <summary>
/// Runs Mustang, which checks invoices by the official rules. It is downloaded once, and runs with Java in Docker or
/// with the program named by FOLIKON_JAVA.
/// </summary>
internal static partial class Mustang
{
    private const string Image = "eclipse-temurin:21-jre-alpine", Version = "2.27.0", Sha256 = "731ec37f62048202ca28b0d05c4e66ec96363acd547ae0c39fec1d979a83bb70";
    private const string FrenchRules = "xslt/XP_Z12_014/BR-FR-Flux2-Schematron-CII_V1.4.04.xslt";
    private const string SchemaError = "18";

    // The jar is large and slow to read from another system, so it is copied. The programs run only for seconds, for which the simple compiler is enough.
    private static readonly string[] Options = ["-Dfile.encoding=UTF-8", "-Dstdout.encoding=UTF-8", "-Dstderr.encoding=UTF-8", "-XX:+UseSerialGC", "-XX:TieredStopAtLevel=1", "-Xmx1g"];

    private static readonly SemaphoreSlim Running = new(2);
    private static readonly Lazy<Task<string>> Jar = new(FindJarAsync);

    /// <summary>Checks all files of a folder, XML and PDF. This is done in one run, because starting takes much longer than checking a file.</summary>
    public static async Task<IReadOnlyList<MustangResult>> ValidateAsync(string folder, CancellationToken ct)
    {
        var (output, log) = await RunAsync(folder, f => $"-jar {{jar}} --disable-file-logging --action validateExpectValid --no-notices -d {f}", ct);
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
        return results.Select(r => r.File).Order().SequenceEqual(expected) ? results : throw NoReport(output, log);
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
        var (output, log) = await RunAsync(folder, f => $"-cp {{jar}} net.sf.saxon.Transform -s:{f} -o:{{reports}} -xsl:jar:{{jarUri}}!/{FrenchRules}", ct, reports);
        var names = Directory.GetFiles(folder).Select(f => Path.GetFileName(f)).ToList();
        if (names.Exists(n => !File.Exists(Path.Combine(reports, n)))) throw NoReport(output, log);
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

    private static InvalidOperationException NoReport(string output, string log) =>
        new($"Mustang gave no complete report. Start Docker or set FOLIKON_JAVA to Java 17 or later. Its output was:\n{log}\n{output}");

    /// <param name="folder">The folder with the files.</param>
    /// <param name="command">Makes the arguments for Java from the place where the program sees the folder. {jar} and {jarUri} stand for the place of the program.</param>
    /// <param name="reports">A folder for what the program writes, which {reports} stands for, or null.</param>
    private static async Task<(string Output, string Log)> RunAsync(string folder, Func<string, string> command, CancellationToken ct, string? reports = null)
    {
        var jar = await Jar.Value.WaitAsync(ct);
        var java = Environment.GetEnvironmentVariable("FOLIKON_JAVA");
        ProcessStartInfo start;
        if (string.IsNullOrEmpty(java))
        {
            const string inside = "/tmp/mustang.jar";
            var line = $"cp /mustang/{Path.GetFileName(jar)} {inside} && java {string.Join(' ', Options)} {Fill(command("/data"), inside, "file:" + inside)}";
            string[] output = reports is null ? [] : ["-v", $"{reports}:/reports"];
            start = new("docker", ["run", "--rm", "-v", $"{Path.GetDirectoryName(jar)}:/mustang:ro", "-v", $"{folder}:/data:ro", .. output, Image, "sh", "-c", line.Replace("{reports}", "/reports", StringComparison.Ordinal)]);
        }
        else
        {
            // Each argument on its own, so that spaces in paths do no harm.
            start = new(java, [.. Options, .. command("{folder}").Split(' ').Select(a => Fill(a, jar, new Uri(jar).AbsoluteUri).Replace("{folder}", folder, StringComparison.Ordinal).Replace("{reports}", reports, StringComparison.Ordinal))]);
        }
        start.RedirectStandardOutput = start.RedirectStandardError = true;
        start.StandardOutputEncoding = start.StandardErrorEncoding = Encoding.UTF8;

        await Running.WaitAsync(ct);
        try
        {
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync(ct);
            var log = process.StandardError.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);
            return (await output, (await log).ReplaceLineEndings("\n"));
        }
        catch (Win32Exception e)
        {
            throw new InvalidOperationException($"Could not run '{start.FileName}'. Start Docker or set FOLIKON_JAVA to Java 17 or later.", e);
        }
        finally { Running.Release(); }

        static string Fill(string text, string jar, string jarUri) => text.Replace("{jarUri}", jarUri, StringComparison.Ordinal).Replace("{jar}", jar, StringComparison.Ordinal);
    }

    private static async Task<string> FindJarAsync()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Folikon.slnx"))) folder = folder.Parent;
        var tools = Directory.CreateDirectory(Path.Combine(folder?.FullName ?? throw new InvalidOperationException("The repository was not found."), "artifacts", "tools"));
        var path = Path.Combine(tools.FullName, $"Mustang-CLI-{Version}.jar");
        if (!File.Exists(path))
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            var content = await http.GetByteArrayAsync($"https://github.com/ZUGFeRD/mustangproject/releases/download/core-{Version}/Mustang-CLI-{Version}.jar");
            var temporary = $"{path}.{Guid.NewGuid():N}";
            await File.WriteAllBytesAsync(temporary, content);
            File.Move(temporary, path, overwrite: true);
        }
        await using var file = File.OpenRead(path);
        var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(file));
        return hash == Sha256 ? path : throw new InvalidOperationException($"{path} is not the expected file. Its SHA-256 is {hash}. Delete it to download it again.");
    }
}
