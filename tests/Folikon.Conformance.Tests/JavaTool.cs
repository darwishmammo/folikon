using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace Folikon.Conformance.Tests;

/// <summary>A folder that a program works with.</summary>
/// <param name="Name">What stands for it in the command, in braces.</param>
/// <param name="Path">Where it is.</param>
/// <param name="IsWritten">True if the program writes into it.</param>
/// <param name="IsCopied">True if a container copies it first, because reading many small files from another system is slow.</param>
internal sealed record ToolFolder(string Name, string Path, bool IsWritten = false, bool IsCopied = false);

/// <summary>
/// Programs in Java that check files by the official rules. They are downloaded once, and run with Java in Docker or with
/// the program named by FOLIKON_JAVA.
/// </summary>
internal static class JavaTool
{
    private const string Image = "eclipse-temurin:21-jre-alpine";

    // The programs run only for seconds, for which the simple compiler is enough.
    private static readonly string[] Options = ["-Dfile.encoding=UTF-8", "-Dstdout.encoding=UTF-8", "-Dstderr.encoding=UTF-8", "-XX:+UseSerialGC", "-XX:TieredStopAtLevel=1", "-Xmx1g"];

    private static readonly SemaphoreSlim Running = new(2);

    /// <summary>Runs a program, and returns what it writes.</summary>
    /// <param name="jar">The program.</param>
    /// <param name="command">What follows the options of Java, separated by spaces. {jar} and {jarUri} stand for the place of the program, and the name of a folder in braces for its place.</param>
    /// <param name="folders">The folders that the command names.</param>
    /// <param name="ct">Stops waiting.</param>
    public static async Task<(string Output, string Log)> RunAsync(string jar, string command, IReadOnlyList<ToolFolder> folders, CancellationToken ct)
    {
        var java = Environment.GetEnvironmentVariable("FOLIKON_JAVA");
        ProcessStartInfo start;
        if (string.IsNullOrEmpty(java))
        {
            // The program is large and slow to read from another system as well.
            const string inside = "/tmp/program.jar";
            string[] copies = [$"cp /tools/{Path.GetFileName(jar)} {inside}", .. folders.Where(f => f.IsCopied).Select(f => $"cp -r /{f.Name} /tmp/{f.Name}")];
            var line = $"{string.Join(" && ", copies)} && java {string.Join(' ', Options)} {Fill(command, inside, "file:" + inside, f => (f.IsCopied ? "/tmp/" : "/") + f.Name)}";
            start = new("docker", ["run", "--rm", "-v", $"{Path.GetDirectoryName(jar)}:/tools:ro", .. folders.SelectMany(f => new[] { "-v", $"{f.Path}:/{f.Name}{(f.IsWritten ? "" : ":ro")}" }), Image, "sh", "-c", line]);
        }
        else
        {
            // Each argument on its own, so that spaces in paths do no harm.
            start = new(java, [.. Options, .. command.Split(' ').Select(a => Fill(a, jar, new Uri(jar).AbsoluteUri, f => f.Path))]);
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
            return ((await output).ReplaceLineEndings("\n"), (await log).ReplaceLineEndings("\n"));
        }
        catch (Win32Exception e)
        {
            throw new InvalidOperationException($"Could not run '{start.FileName}'. Start Docker or set FOLIKON_JAVA to Java 17 or later.", e);
        }
        finally { Running.Release(); }

        string Fill(string text, string program, string programUri, Func<ToolFolder, string> place) =>
            folders.Aggregate(text.Replace("{jarUri}", programUri, StringComparison.Ordinal).Replace("{jar}", program, StringComparison.Ordinal), (t, f) => t.Replace($"{{{f.Name}}}", place(f), StringComparison.Ordinal));
    }

    /// <summary>What to say if a program gave no complete report.</summary>
    public static InvalidOperationException NoReport(string name, string output, string log) =>
        new($"{name} gave no complete report. Start Docker or set FOLIKON_JAVA to Java 17 or later. Its output was:\n{log}\n{output}");

    /// <summary>Downloads a file, unless it is already there, and makes sure that it is the expected one.</summary>
    /// <returns>Its place in the folder 'artifacts/tools' of the repository.</returns>
    public static async Task<string> DownloadAsync(string url, string sha256)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Folikon.slnx"))) folder = folder.Parent;
        var tools = Directory.CreateDirectory(Path.Combine(folder?.FullName ?? throw new InvalidOperationException("The repository was not found."), "artifacts", "tools"));
        var path = Path.Combine(tools.FullName, url[(url.LastIndexOf('/') + 1)..]);
        if (!File.Exists(path))
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            var content = await http.GetByteArrayAsync(url);
            var temporary = $"{path}.{Guid.NewGuid():N}";
            await File.WriteAllBytesAsync(temporary, content);
            File.Move(temporary, path, overwrite: true);
        }
        await using var file = File.OpenRead(path);
        var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(file));
        return hash == sha256 ? path : throw new InvalidOperationException($"{path} is not the expected file. Its SHA-256 is {hash}. Delete it to download it again.");
    }
}
