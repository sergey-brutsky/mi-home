using System;
using Microsoft.Extensions.Logging;

namespace MiHomeLib;

public sealed class MiioDeviceOptions
{
    /// <summary>Required. Device IP address.</summary>
    public string Ip { get; init; } = null!;
    /// <summary>Required. miIO token, 32 hexadecimal characters.</summary>
    public string Token { get; init; } = null!;
    /// <summary>Optional logger factory. Null uses the default MiHomeLib factory where logging is available.</summary>
    public ILoggerFactory? LoggerFactory { get; init; }
    public TimeSpan ResponseTimeout { get; init; } = TimeSpan.FromSeconds(10);
}
