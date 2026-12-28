using System;
using System.Diagnostics;

namespace MiHomeLib.Helpers;

/// <summary>
/// Time for deadlines and elapsed-time checks. A change of the system clock, e.g. NTP setting the time of a device
/// without a battery-backed clock after boot, does not move it.
/// </summary>
internal static class MonotonicTime
{
    private static readonly DateTime Start = DateTime.UtcNow;
    private static readonly Stopwatch Watch = Stopwatch.StartNew();
    private static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(1);

    /// <summary>UTC time that advances with a stopwatch; changes of the system clock do not move it.</summary>
    public static DateTime UtcNow => Start + Watch.Elapsed;

    /// <summary>Converts a system-clock time taken a moment ago to the <see cref="UtcNow"/> scale.</summary>
    public static DateTime FromWallClock(DateTime wallUtc) => FromWallClock(wallUtc, DateTime.UtcNow, UtcNow);

    internal static DateTime FromWallClock(DateTime wallUtc, DateTime wallNow, DateTime monotonicNow)
    {
        var offset = monotonicNow - wallNow;
        // The two clocks drift apart slowly; a larger difference means the system clock was changed.
        return offset.Duration() < Tolerance ? wallUtc : wallUtc + offset;
    }
}
