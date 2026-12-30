using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;
using Xunit.Abstractions;

namespace MiHomeUnitTests.Protocols;

/// <summary>
/// Compiles every C# block from the documentation against the MiHomeLib assembly. A block that starts
/// with the <c>// doc:skip</c> comment is not compiled; it is reserved for fragments that are not
/// compilable by design, such as bare signatures.
/// </summary>
public sealed class DocumentationSamplesTests
{
    private const string SkipMarker = "// doc:skip";
    private const string WikiDirectoryName = "mi-home.wiki";

    private static readonly string[] StandardUsings =
    [
        "System",
        "System.Linq",
        "System.Threading",
        "System.Threading.Tasks",
        "MiHomeLib",
        "MiHomeLib.Devices",
        "MiHomeLib.MiioDevices",
        "MiHomeLib.MqttGateway",
        "MiHomeLib.XiaomiGateway2",
    ];

    private static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.Latest);

    private readonly ITestOutputHelper _output;

    public DocumentationSamplesTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void Documentation_CSharp_Samples_Compile()
    {
        var repositoryRoot = FindRepositoryRoot();
        var documentationFiles = GetDocumentationFiles(repositoryRoot);
        var blocks = documentationFiles.SelectMany(file => ExtractBlocks(repositoryRoot, file)).ToList();
        var skipped = blocks.Where(block => ShouldSkip(block.Text)).ToList();
        var compiled = blocks.Where(block => !ShouldSkip(block.Text)).ToList();

        _output.WriteLine(
            $"Documentation samples: {blocks.Count} C# block(s) in {documentationFiles.Count} file(s); " +
            $"{compiled.Count} compiled, {skipped.Count} skipped with '{SkipMarker}'.");
        foreach (var block in skipped)
            _output.WriteLine($"Skipped {block.DisplayName}, block {block.Number}: {FirstLine(block.Text)}");

        Assert.True(blocks.Count > 0, "No C# documentation blocks were found.");

        var references = CreateReferences();
        var failures = new List<string>();
        foreach (var block in compiled)
        {
            var (source, blockLines) = BuildSource(block.Text, out var standalone);
            var syntaxTree = CSharpSyntaxTree.ParseText(source, ParseOptions, path: block.DisplayName);
            var compilation = CSharpCompilation.Create(
                "DocumentationSamples",
                [syntaxTree],
                references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

            var errors = compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
            failures.AddRange(errors.Select(diagnostic => FormatFailure(block, diagnostic, blockLines, standalone)));
        }

        Assert.True(failures.Count == 0,
            $"C# documentation samples failed to compile: {failures.Count} error(s).{Environment.NewLine}" +
            string.Join(Environment.NewLine, failures));
    }

    private static string FormatFailure(
        DocumentationBlock block,
        Diagnostic diagnostic,
        IReadOnlyList<int?> blockLines,
        bool standalone)
    {
        var position = diagnostic.Location.GetLineSpan().StartLinePosition;
        var blockLine = position.Line >= 0 && position.Line < blockLines.Count ? blockLines[position.Line] : null;
        var location = blockLine is null
            ? $"{block.DisplayName}, block {block.Number} (generated wrapper)"
            : $"{block.DisplayName}, block {block.Number}, line {blockLine + 1}" +
              (standalone ? string.Empty : " of the block");
        return $"{location}: {diagnostic.Id}: {diagnostic.GetMessage()}";
    }

    /// <summary>
    /// A block that declares a class, record, or namespace is compiled as a whole file. Other blocks
    /// are compiled as the body of <c>static async Task Sample(string ip, string token, string did)</c>,
    /// with the standard using set and a <c>XiaomiGateway2</c> local named <c>gateway</c> when the
    /// fragment uses one. Leading using directives are moved above the wrapper.
    /// </summary>
    private static (string Source, IReadOnlyList<int?> BlockLines) BuildSource(string text, out bool standalone)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        standalone = IsStandalone(text);
        if (standalone)
            return (string.Join("\n", lines), Enumerable.Range(0, lines.Length).Select(index => (int?)index).ToArray());

        var source = new List<string>();
        var blockLines = new List<int?>();
        void Add(string line, int? blockLine)
        {
            source.Add(line);
            blockLines.Add(blockLine);
        }

        foreach (var standardUsing in StandardUsings)
            Add($"using {standardUsing};", null);

        var bodyStart = 0;
        while (bodyStart < lines.Length)
        {
            var trimmed = lines[bodyStart].Trim();
            if (trimmed.Length == 0)
            {
                bodyStart++;
                continue;
            }

            if (!IsUsingDirective(trimmed))
                break;

            Add(trimmed, bodyStart);
            bodyStart++;
        }

        Add(string.Empty, null);
        Add("internal static class DocumentationSampleHost", null);
        Add("{", null);
        Add("    public static async Task Sample(string ip, string token, string did)", null);
        Add("    {", null);

        var usesGateway = Regex.IsMatch(text, @"\bgateway\b");
        var declaresGateway = Regex.IsMatch(text, @"\b(?:var|XiaomiGateway2|MqttGatewayBase|IGateway2Writer)\s+gateway\b");
        if (usesGateway && !declaresGateway)
            Add("        var gateway = new XiaomiGateway2(ip, token);", null);

        for (var index = bodyStart; index < lines.Length; index++)
            Add(lines[index], index);

        Add("    }", null);
        Add("}", null);
        return (string.Join("\n", source), blockLines);
    }

    private static bool IsUsingDirective(string line) =>
        line.StartsWith("using ", StringComparison.Ordinal) && line.EndsWith(';');

    private static bool IsStandalone(string text)
    {
        var root = CSharpSyntaxTree.ParseText(text, ParseOptions).GetRoot();
        return root.DescendantNodes().Any(node =>
            node is BaseNamespaceDeclarationSyntax or ClassDeclarationSyntax or RecordDeclarationSyntax);
    }

    private static bool ShouldSkip(string text) =>
        FirstLine(text).StartsWith(SkipMarker, StringComparison.Ordinal);

    private static string FirstLine(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n')
            .Select(line => line.Trim())
            .FirstOrDefault(line => line.Length > 0) ?? string.Empty;

    private static IReadOnlyList<MetadataReference> CreateReferences()
    {
        // The trusted platform assemblies already contain the test dependencies. The output directory
        // is added as a fallback (deduplicated by file name) for packages that are only present there,
        // such as the logging packages used by the README examples.
        var paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        void Add(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return;
            paths.TryAdd(Path.GetFileName(path), path);
        }

        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string trustedAssemblies)
        {
            foreach (var path in trustedAssemblies.Split(Path.PathSeparator))
                Add(path);
        }

        foreach (var path in Directory.EnumerateFiles(AppContext.BaseDirectory, "*.dll"))
            Add(path);

        Add(typeof(MiHomeLib.MiHomeDiagnostics).Assembly.Location);

        var references = new List<MetadataReference>();
        foreach (var path in paths.Values)
        {
            try
            {
                references.Add(MetadataReference.CreateFromFile(path));
            }
            catch (BadImageFormatException)
            {
                // Native libraries copied next to the managed ones are not metadata references.
            }
        }

        return references;
    }

    private List<string> GetDocumentationFiles(string repositoryRoot)
    {
        var files = new List<string> { Path.Combine(repositoryRoot, "README.md") };
        var libraryReadme = Path.Combine(repositoryRoot, "MiHomeLib", "README.md");
        if (File.Exists(libraryReadme))
            files.Add(libraryReadme);

        var wikiDirectory = Path.GetFullPath(Path.Combine(repositoryRoot, "..", WikiDirectoryName));
        if (Directory.Exists(wikiDirectory))
        {
            files.AddRange(Directory
                .EnumerateFiles(wikiDirectory, "*.md", SearchOption.AllDirectories)
                .OrderBy(path => path, StringComparer.Ordinal));
            _output.WriteLine($"Wiki clone found at '{wikiDirectory}'; all its .md pages are checked.");
        }
        else
        {
            _output.WriteLine(
                $"Wiki clone not found at '{wikiDirectory}'; only README.md and MiHomeLib/README.md were checked.");
        }

        return files.Where(File.Exists).ToList();
    }

    private static List<DocumentationBlock> ExtractBlocks(string repositoryRoot, string file)
    {
        var displayName = Path.GetRelativePath(repositoryRoot, file);
        var lines = File.ReadAllLines(file);
        var blocks = new List<DocumentationBlock>();
        var blockNumber = 0;
        var index = 0;
        while (index < lines.Length)
        {
            var line = lines[index];
            var trimmed = line.Trim();
            if (!trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                index++;
                continue;
            }

            var language = trimmed[3..].Trim();
            var content = new List<string>();
            index++;
            while (index < lines.Length && lines[index].Trim() != "```")
            {
                content.Add(lines[index]);
                index++;
            }
            index++;

            if (!language.Equals("csharp", StringComparison.OrdinalIgnoreCase))
                continue;

            blockNumber++;
            blocks.Add(new DocumentationBlock(displayName, blockNumber, string.Join("\n", content)));
        }

        return blocks;
    }

    private static string FindRepositoryRoot()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            var directory = new DirectoryInfo(start);
            while (directory is not null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "MiHome.sln")))
                    return directory.FullName;
                directory = directory.Parent;
            }
        }

        throw new InvalidOperationException("The repository root (the directory with MiHome.sln) was not found.");
    }

    private sealed record DocumentationBlock(string DisplayName, int Number, string Text);
}
