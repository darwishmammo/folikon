using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Folikon.Conformance.Tests;

internal sealed record VeraResult(string File, string Flavour, bool Compliant, string Details);

/// <summary>Runs veraPDF, in Docker by default or as the local command named by FOLIKON_VERAPDF.</summary>
internal static class VeraPdf
{
    private const string Image = "verapdf/cli:v1.30.4";
    private static readonly string[] Flavours = ["3a", "ua1"];

    /// <summary>Checks every file against PDF/A-3a and PDF/UA-1. All files must be in one folder.</summary>
    public static async Task<IReadOnlyList<VeraResult>> ValidateAsync(IReadOnlyCollection<string> pdfPaths, CancellationToken ct)
    {
        var results = await Task.WhenAll(Flavours.Select(flavour => RunAsync(pdfPaths, flavour, ct)));
        return [.. results.SelectMany(r => r)];
    }

    private static async Task<IEnumerable<VeraResult>> RunAsync(IReadOnlyCollection<string> paths, string flavour, CancellationToken ct)
    {
        var folder = paths.Select(Path.GetDirectoryName).Distinct().Single()!;
        string[] options = ["--format", "json", "-f", flavour];
        var local = Environment.GetEnvironmentVariable("FOLIKON_VERAPDF");
        var start = string.IsNullOrEmpty(local)
            ? new ProcessStartInfo("docker", ["run", "--rm", "-v", $"{folder}:/data:ro", Image, .. options, .. paths.Select(p => "/data/" + Path.GetFileName(p))])
            : new ProcessStartInfo(local, [.. options, .. paths]);
        start.RedirectStandardOutput = start.RedirectStandardError = true;
        start.StandardOutputEncoding = Encoding.UTF8;

        var (output, errors) = await ReadAsync(start, ct);
        try
        {
            using var report = JsonDocument.Parse(output);
            var jobs = report.RootElement.GetProperty("report").GetProperty("jobs").EnumerateArray().ToList();
            return paths.Select(path => ToResult(path, flavour, jobs)).ToList();
        }
        catch (JsonException)
        {
            throw new InvalidOperationException($"veraPDF gave no report. Start Docker or set FOLIKON_VERAPDF. Its output was:\n{errors}\n{output}");
        }
    }

    private static async Task<(string Output, string Errors)> ReadAsync(ProcessStartInfo start, CancellationToken ct)
    {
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
            throw new InvalidOperationException($"Could not run '{start.FileName}'. Start Docker or set FOLIKON_VERAPDF.", e);
        }
    }

    private static VeraResult ToResult(string path, string flavour, List<JsonElement> jobs)
    {
        var job = jobs.FirstOrDefault(j => Path.GetFileName(j.GetProperty("itemDetails").GetProperty("name").GetString()) == Path.GetFileName(path));
        if (job.ValueKind == JsonValueKind.Undefined)
            return new(path, flavour, false, "veraPDF did not check this file.");
        if (job.TryGetProperty("taskException", out var exception))
            return new(path, flavour, false, exception.GetProperty("exceptionMessage").GetString()!);

        var validations = job.GetProperty("validationResult").EnumerateArray().ToList();
        var compliant = validations.Count > 0 && validations.All(v => v.GetProperty("compliant").GetBoolean());
        return new(path, flavour, compliant, string.Join("\n", validations.SelectMany(Failures)));
    }

    private static IEnumerable<string> Failures(JsonElement validation) =>
        from rule in validation.GetProperty("details").GetProperty("ruleSummaries").EnumerateArray()
        where rule.GetProperty("ruleStatus").GetString() == "FAILED"
        let first = rule.GetProperty("checks").EnumerateArray().FirstOrDefault()
        select $"{rule.GetProperty("specification")} {rule.GetProperty("clause")}-{rule.GetProperty("testNumber")}: " +
               $"{rule.GetProperty("description")}\n    {(first.ValueKind == JsonValueKind.Object ? $"{first.GetProperty("errorMessage")} at {first.GetProperty("context")}" : "")}";
}
