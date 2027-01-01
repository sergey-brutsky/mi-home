using System;
using Microsoft.Extensions.Logging;

namespace MiHomeLib;

/// <summary>Connection settings for a device reached directly over miIO.</summary>
public sealed class MiioDeviceOptions
{
    /// <summary>Required. Device IP address.</summary>
    public string Ip { get; init; } = null!;
    /// <summary>Required. miIO token, 32 hexadecimal characters.</summary>
    public string Token { get; init; } = null!;
    /// <summary>Optional logger factory. Null uses the default MiHomeLib factory where logging is available.</summary>
    public ILoggerFactory? LoggerFactory { get; init; }
    /// <summary>Time allowed for a miIO exchange, including retries.</summary>
    public TimeSpan ResponseTimeout { get; init; } = TimeSpan.FromSeconds(10);
}
