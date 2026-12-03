using System;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;

namespace MiHomeLib;

public sealed class MqttGatewayOptions
{
    public string Ip { get; init; } = null!;
    public string Token { get; init; } = null!;
    /// <summary>Required for Multimode Gateway 2 and Aqara Hub E1. Optional for Multimode Gateway.</summary>
    public string Did { get; init; } = "";
    public int MqttPort { get; init; } = 1883;
    public ILoggerFactory? LoggerFactory { get; init; }
    public TimeSpan MiioResponseTimeout { get; init; } = TimeSpan.FromSeconds(10);
    /// <summary>Null keeps the default delays of 1, 2, 5, 10, and 30 seconds.</summary>
    public IReadOnlyList<TimeSpan>? ReconnectDelays { get; init; }
}
