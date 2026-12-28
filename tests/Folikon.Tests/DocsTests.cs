using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Folikon.Core.Tests;
using Folikon.Samples.Guide;

namespace Folikon.Tests;

/// <summary>People copy what the documentation shows. So all of it has to work, and nothing in it may lead nowhere.</summary>
public partial class DocsTests
{
    private static readonly string Root = Path.GetFullPath(Path.Combine(ThisFolder(), "..", ".."));

    private static readonly IReadOnlyList<string> Pages = [.. Directory.GetFiles(Root, "*.md"), Path.Combine(Root, "src", "Folikon.EInvoice", "README.md"), .. Directory.GetFiles(Path.Combine(Root, "docs"), "*.md"), .. Directory.GetFiles(Path.Combine(Root, "docs", "guide"), "*.md")];

    /// <summary>Everything that is compiled and run: the samples of the guide, the examples, and those of the two readmes.</summary>
    private static readonly IReadOnlyList<string> Sources =
    [
        .. Directory.GetFiles(Path.Combine(Root, "tests", "Samples", "Guide"), "*.cs"),
        .. Directory.Exists(Path.Combine(Root, "examples")) ? Directory.GetFiles(Path.Combine(Root, "examples"), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)) : [],
        Path.Combine(Root, "tests", "Folikon.EInvoice.Tests", "ReadmeExample.cs"),
    ];

    [Fact]
    public void Every_code_sample_is_compiled()
    {
        var sources = Sources.Select(f => "\n" + Plain(Folder().Replace(File.ReadAllText(f), "$1"))).ToList();
        var samples = Pages.SelectMany(p => CodeBlock().Matches(File.ReadAllText(p).ReplaceLineEndings("\n")).Select(m => (Page: p, Code: m.Groups[1].Value))).ToList();
        Assert.True(samples.Count > 20, "Too few samples were found.");
        var missing = samples.Where(s => !sources.Exists(source => source.Contains("\n" + Plain(s.Code), StringComparison.Ordinal))).Select(s => $"{Path.GetRelativePath(Root, s.Page)}:\n{s.Code}").ToList();
        Assert.True(missing.Count == 0, "This code is in no file that is compiled. Add it to tests/Samples/Guide or to an example:\n\n" + string.Join("\n", missing));

        // Indentation and empty lines do not matter.
        static string Plain(string code) => string.Concat(code.ReplaceLineEndings("\n").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Select(l => l + "\n"));
    }

    [Fact]
    public void Every_code_sample_runs()
    {
        var folder = Directory.CreateTempSubdirectory("folikon").FullName;
        try
        {
            foreach (var (name, create) in GuideSamples.All)
            {
                var document = create(folder);
                using var pdf = new PdfInspector(document.ToArray());
                Assert.True(pdf.Pdf.NumberOfPages > 0, name);
                Assert.Empty(document.Warnings);
            }
            Assert.True(Directory.GetFiles(folder, "*.pdf").Length >= GuideSamples.All.Count);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void Every_message_is_explained()
    {
        var used = Directory.GetFiles(Path.Combine(Root, "src"), "*.cs", SearchOption.AllDirectories).SelectMany(f => Code().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value)).Distinct().Order(StringComparer.Ordinal);
        var explained = MessageHeading().Matches(File.ReadAllText(Path.Combine(Root, "docs", "messages.md"))).Select(m => m.Groups[1].Value);
        Assert.Equal(used, explained);
    }

    [Fact]
    public void Every_link_leads_somewhere()
    {
        var broken = new List<string>();
        foreach (var page in Pages)
        {
            var text = File.ReadAllText(page);
            foreach (var target in Link().Matches(text).Select(m => m.Groups[1].Value + m.Groups[2].Value).Where(t => !t.Contains("://", StringComparison.Ordinal) && !t.StartsWith("mailto:", StringComparison.Ordinal)))
            {
                var parts = target.Split('#');
                var path = parts[0].Length == 0 ? page : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(page)!, parts[0]));
                var exists = File.Exists(path) || Directory.Exists(path);
                if (exists && parts.Length > 1) exists = Heading().Matches(File.ReadAllText(path)).Any(h => AnchorOf(h.Groups[1].Value.Trim()) == parts[1]);
                if (!exists) broken.Add($"{Path.GetRelativePath(Root, page)}: {target}");
            }
        }
        Assert.True(broken.Count == 0, "These links lead nowhere:\n" + string.Join("\n", broken));

        // As GitHub does it.
        static string AnchorOf(string heading) => string.Concat(heading.ToLowerInvariant().Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_')).Replace(' ', '-');
    }

    private static string ThisFolder([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;

    [GeneratedRegex("```csharp\n(.*?)```", RegexOptions.Singleline)]
    private static partial Regex CodeBlock();

    /// <summary>The samples save their files in a folder of the test. The pages only show the name.</summary>
    [GeneratedRegex("""Path\.Combine\(folder, ("[^"]+")\)""")]
    private static partial Regex Folder();

    [GeneratedRegex("\"(FOL[0-9]{3})\"")]
    private static partial Regex Code();

    [GeneratedRegex("^## (FOL[0-9]{3})", RegexOptions.Multiline)]
    private static partial Regex MessageHeading();

    [GeneratedRegex("""\]\(([^)\s]+)\)|src="([^"]+)""")]
    private static partial Regex Link();

    [GeneratedRegex("^#{1,6} (.+)$", RegexOptions.Multiline)]
    private static partial Regex Heading();
}
