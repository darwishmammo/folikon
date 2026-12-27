using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace Folikon.Conformance.Tests;

internal sealed record MustangResult(string File, bool IsValid, IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings);

/// <summary>
/// Runs Mustang, which checks invoices by the official rules. It is downloaded once, and runs with Java in Docker or
/// with the program named by FOLIKON_JAVA.
/// </summary>
internal static class Mustang
{
    private const string Image = "eclipse-temurin:21-jre-alpine", Version = "2.27.0", Sha256 = "731ec37f62048202ca28b0d05c4e66ec96363acd547ae0c39fec1d979a83bb70";
    private const string FrenchRules = "xslt/XP_Z12_014/BR-FR-Flux2-Schematron-CII_V1.4.04.xslt";

    // More at the same time would only slow each other down.
    private static readonly SemaphoreSlim Running = new(4);
    private static readonly Lazy<Task<string>> Jar = new(FindJarAsync);

    /// <summary>Checks each file, XML or PDF, and tells what is wrong with it.</summary>
    public static async Task<IReadOnlyList<MustangResult>> ValidateAsync(IEnumerable<string> files, CancellationToken ct) => await Task.WhenAll(files.Select(async file =>
    {
        var (output, errors) = await RunAsync(file, f => ["-jar", "{jar}", "--disable-file-logging", "--action", "validate", "--no-notices", "--source", f], ct);
        var report = Parse(output, errors, "<validation");
        return new MustangResult(file, report.Elements("summary").Last().Attribute("status")!.Value == "valid",
            [.. Messages("error"), .. Messages("exception")], [.. Messages("warning")]);

        IEnumerable<string> Messages(string kind) => report.Descendants(kind).Select(e => e.Value.Trim());
    }));

    /// <summary>Checks all files of a folder in one run, which takes hardly longer than one file. Tells only whether all are valid.</summary>
    public static async Task<bool> AreAllValidAsync(string folder, CancellationToken ct)
    {
        var (output, errors) = await RunAsync(folder, f => ["-jar", "{jar}", "--disable-file-logging", "--action", "validateExpectValid", "--no-notices", "-d", f], ct);
        // It writes the good result to one stream, and the bad one to the other.
        if (output.Contains("Overall test result: valid", StringComparison.Ordinal)) return true;
        return errors.Contains("Testing file", StringComparison.Ordinal) ? false : throw NoReport(output, errors);
    }

    /// <summary>The additional rules for invoices between French companies that an XML file breaks. Mustang itself does not apply them to this profile.</summary>
    public static async Task<IReadOnlyList<string>> FindFrenchErrorsAsync(string xmlPath, CancellationToken ct)
    {
        XNamespace svrl = "http://purl.oclc.org/dsdl/svrl";
        var (output, errors) = await RunAsync(xmlPath, f => ["-cp", "{jar}", "net.sf.saxon.Transform", $"-s:{f}", $"-xsl:jar:file:{{jar}}!/{FrenchRules}"], ct);
        var report = Parse(output, errors, "<?xml");
        if (!report.Descendants(svrl + "fired-rule").Any()) throw new InvalidOperationException("No French rule was applied.");
        return [.. report.Descendants(svrl + "failed-assert").Select(e => $"{e.Attribute("id")?.Value}: {string.Join(' ', e.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))}")];
    }

    private static XElement Parse(string output, string errors, string start)
    {
        var place = output.IndexOf(start, StringComparison.Ordinal);
        return place >= 0 ? XElement.Parse(output[place..].Trim()) : throw NoReport(output, errors);
    }

    private static InvalidOperationException NoReport(string output, string errors) =>
        new($"Mustang gave no report. Start Docker or set FOLIKON_JAVA to Java 17 or later. Its output was:\n{errors}\n{output}");

    /// <param name="input">The file or folder that is checked.</param>
    /// <param name="arguments">Makes the arguments for Java from the place where the program sees the input. {jar} stands for the place of the jar.</param>
    private static async Task<(string Output, string Errors)> RunAsync(string input, Func<string, string[]> arguments, CancellationToken ct)
    {
        var jar = await Jar.Value.WaitAsync(ct);
        string[] options = ["-Dfile.encoding=UTF-8", "-Dstdout.encoding=UTF-8", "-XX:+UseSerialGC", "-Xmx1g"];
        var java = Environment.GetEnvironmentVariable("FOLIKON_JAVA");
        var start = string.IsNullOrEmpty(java)
            ? new ProcessStartInfo("docker", ["run", "--rm", "-v", $"{jar}:/mustang.jar:ro", "-v", $"{input}:/data/{Path.GetFileName(input)}:ro", Image, "java", .. options, .. arguments($"/data/{Path.GetFileName(input)}").Select(a => a.Replace("{jar}", "/mustang.jar", StringComparison.Ordinal))])
            : new ProcessStartInfo(java, [.. options, .. arguments(input).Select(a => a.Replace("file:{jar}", new Uri(jar).AbsoluteUri, StringComparison.Ordinal).Replace("{jar}", jar, StringComparison.Ordinal))]);
        start.RedirectStandardOutput = start.RedirectStandardError = true;
        start.StandardOutputEncoding = Encoding.UTF8;

        await Running.WaitAsync(ct);
        try
        {
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync(ct);
            var errors = process.StandardError.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);
            return (await output, await errors);
        }
        catch (Win32Exception e)
        {
            throw new InvalidOperationException($"Could not run '{start.FileName}'. Start Docker or set FOLIKON_JAVA to Java 17 or later.", e);
        }
        finally { Running.Release(); }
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
