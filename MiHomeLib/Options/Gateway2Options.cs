using System;
using Microsoft.Extensions.Logging;

namespace MiHomeLib;

/// <summary>Connection and discovery settings for a Xiaomi Gateway 2.</summary>
public sealed class Gateway2Options
{
    /// <summary>IP address used to contact the gateway before discovery.</summary>
    public string Ip { get; init; } = null!;
    /// <summary>miIO token for commands sent directly to the gateway.</summary>
    public string Token { get; init; } = null!;
    /// <summary>SID used to select a specific gateway when several share the multicast group.</summary>
    public string? GatewaySid { get; init; }
    /// <summary>
    /// IPv4 address of this computer's network interface that reaches the gateway, for a computer with several interfaces.
    /// Null leaves the choice to the operating system.
    /// </summary>
    public string? LocalAddress { get; init; }
    /// <summary>Optional logger factory used by the gateway and its devices.</summary>
    public ILoggerFactory? LoggerFactory { get; init; }
    /// <summary>Time allowed for the gateway to answer a discovery request.</summary>
    public TimeSpan DiscoveryTimeout { get; init; } = TimeSpan.FromSeconds(10);
    /// <summary>Time allowed for a miIO exchange, including retries.</summary>
    public TimeSpan MiioResponseTimeout { get; init; } = TimeSpan.FromSeconds(10);
}
