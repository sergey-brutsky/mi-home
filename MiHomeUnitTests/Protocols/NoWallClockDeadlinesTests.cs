using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace MiHomeUnitTests.Protocols;

public sealed class NoWallClockDeadlinesTests
{
    private static readonly Regex WallClock = new(@"\bDateTime(Offset)?\.(UtcNow|Now)\b");

    /// <summary>
    /// The system clock may jump by days (NTP after boot on devices without a battery-backed clock), so deadlines and
    /// elapsed time use MonotonicTime. The system clock is allowed only for times shown to the user.
    /// </summary>
    private static readonly Dictionary<string, int> Allowed = new()
    {
        // The start of the monotonic scale and the conversion of a system-clock time to it.
        [Path.Combine("Helpers", "MonotonicTime.cs")] = 2,
        // Reception time of a message, shown to the user in LastTimeMessageReceived and ValueChange.TimestampUtc.
        [Path.Combine("Helpers", "MessageReception.cs")] = 1,
        [Path.Combine("MqttGateway", "MqttTransport.cs")] = 1,
        [Path.Combine("XiaomiGateway2", "XiaomiGateway2.Discovery.cs")] = 1,
    };

    [Fact]
    public void Library_Uses_The_System_Clock_Only_For_Times_Shown_To_The_User()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "MiHome.sln")))
            root = root.Parent;
        root.Should().NotBeNull("the test must run from a build under the repository root");

        var library = Path.Combine(root!.FullName, "MiHomeLib");
        var violations = new List<string>();
        foreach (var path in Directory.EnumerateFiles(library, "*.cs", SearchOption.AllDirectories))
        {
            if (path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") ||
                path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
                continue;

            var relative = Path.GetRelativePath(library, path);
            var lines = File.ReadAllLines(path);
            var matches = lines
                .Select((line, index) => (line, index))
                .Where(item => WallClock.IsMatch(item.line))
                .ToList();
            Allowed.TryGetValue(relative, out var allowed);
            if (matches.Count == allowed) continue;
            violations.AddRange(matches.Select(item => $"MiHomeLib/{relative}:{item.index + 1}: {item.line.Trim()}"));
            if (matches.Count < allowed)
                violations.Add($"MiHomeLib/{relative}: expected {allowed} occurrence(s), found {matches.Count}; update the allowed list");
        }

        violations.Should().BeEmpty(
            "deadlines and elapsed time must use MonotonicTime; offending lines:{0}{1}",
            Environment.NewLine, string.Join(Environment.NewLine, violations));
    }
}
