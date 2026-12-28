using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace MiHomeUnitTests.Protocols;

public sealed class SelfReferencingInheritdocTests
{
    private static readonly Regex Inheritdoc = new(@"^\s*///\s*<inheritdoc\s+cref=""(?<cref>[^""]+)""\s*/>");

    /// <summary>
    /// An inheritdoc that points to the member it documents inherits nothing, so the member has no description in
    /// IntelliSense. CS1591 is suppressed, so the build does not report it.
    /// </summary>
    [Fact]
    public void Library_Has_No_Inheritdoc_Pointing_To_The_Member_It_Documents()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "MiHome.sln")))
            root = root.Parent;
        root.Should().NotBeNull("the test must run from a build under the repository root");

        var violations = new List<string>();
        foreach (var path in Directory.EnumerateFiles(
            Path.Combine(root!.FullName, "MiHomeLib"), "*.cs", SearchOption.AllDirectories))
        {
            if (path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") ||
                path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
                continue;

            var lines = File.ReadAllLines(path);
            for (var index = 0; index < lines.Length; index++)
            {
                var match = Inheritdoc.Match(lines[index]);
                if (!match.Success) continue;

                var cref = match.Groups["cref"].Value;
                var parenthesis = cref.IndexOf('(');
                if (parenthesis >= 0) cref = cref.Substring(0, parenthesis);
                var name = cref.Substring(cref.LastIndexOf('.') + 1);

                var declaration = index + 1;
                while (declaration < lines.Length && IsCommentOrAttribute(lines[declaration])) declaration++;
                if (declaration >= lines.Length) continue;

                if (Regex.IsMatch(lines[declaration], $@"\b{Regex.Escape(name)}\s*(<[^>]*>)?\s*[\(\{{=]"))
                    violations.Add($"{Path.GetRelativePath(root.FullName, path)}:{index + 1}: {name}");
            }
        }

        violations.Should().BeEmpty(
            "every public member needs its own description; self-referencing inheritdoc found ({0}):{1}{2}",
            violations.Count, Environment.NewLine, string.Join(Environment.NewLine, violations));
    }

    private static bool IsCommentOrAttribute(string line)
    {
        var trimmed = line.TrimStart();
        return trimmed.Length == 0 || trimmed.StartsWith("//", StringComparison.Ordinal) ||
               trimmed.StartsWith("[", StringComparison.Ordinal) || trimmed.StartsWith("#", StringComparison.Ordinal);
    }
}
