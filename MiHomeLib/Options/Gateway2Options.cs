using System;
using Microsoft.Extensions.Logging;

namespace MiHomeLib;

public sealed class Gateway2Options
{
    public string Ip { get; init; }
    public string Token { get; init; }
    public string GatewaySid { get; init; }
    public ILoggerFactory LoggerFactory { get; init; }
    public TimeSpan DiscoveryTimeout { get; init; } = TimeSpan.FromSeconds(10);
    public TimeSpan MiioResponseTimeout { get; init; } = TimeSpan.FromSeconds(10);
}
