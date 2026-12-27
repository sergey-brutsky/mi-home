using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace MiHomeLib.Helpers;

/// <summary>
/// Remembers keys already reported, so a device that keeps sending the same unsupported data logs one warning
/// instead of one per message.
/// </summary>
internal sealed class FirstOccurrences(int capacity = 256)
{
    private readonly ConcurrentDictionary<string, byte> _seen = new();

    /// <summary>True the first time the key is seen; false afterwards and once the set is full.</summary>
    public bool Add(string key) => _seen.Count < capacity && _seen.TryAdd(key, 0);

    /// <summary>Warning for the first occurrence of the key, Debug for the following ones.</summary>
    public LogLevel LevelFor(string key) => Add(key) ? LogLevel.Warning : LogLevel.Debug;
}
