using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace MiHomeUnitTests.Protocols;

public sealed class NoBlockingWaitsTests
{
    /// <summary>
    /// The three ways a library synchronously blocks on a task. They occupy a thread pool thread while the IO
    /// completes and can deadlock a caller that holds a synchronization context.
    /// </summary>
    private static readonly Regex BlockingWait = new(@"\.GetAwaiter\(\)\.GetResult\(\)|\.Result\b|\.Wait\(");

    /// <summary>
    /// The single allowed occurrence: the synchronous <c>Connection.Close</c> (called by <c>Dispose</c> outside the write lock)
    /// waits for a write in flight before it sends DISCONNECT, so the packet never lands inside another one. The wait
    /// is bounded by the operation timeout, the same bound as the write it waits for, and the write releases the gate
    /// before it reports a failure, so the two cannot wait for each other.
    /// </summary>
    private static readonly Regex AllowedWait = new(@"^.*_sendGate\.Wait\(_owner\._operationTimeout\).*$");

    [Fact]
    public void Library_Does_Not_Block_On_Tasks()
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
                var line = lines[index];
                if (!BlockingWait.IsMatch(line) || AllowedWait.IsMatch(line)) continue;
                violations.Add($"{Path.GetRelativePath(root!.FullName, path)}:{index + 1}: {line.Trim()}");
            }
        }

        violations.Should().BeEmpty(
            "the library must not block on tasks; offending lines:{0}{1}",
            Environment.NewLine, string.Join(Environment.NewLine, violations));
    }
}
