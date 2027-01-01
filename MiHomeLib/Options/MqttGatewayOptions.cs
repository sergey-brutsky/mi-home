using System;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;

namespace MiHomeLib;

/// <summary>Connection and discovery settings for a gateway that exposes MQTT.</summary>
public sealed class MqttGatewayOptions
{
    /// <summary>IP address of the gateway.</summary>
    public string Ip { get; init; } = null!;
    /// <summary>miIO token used for property reads and other direct commands.</summary>
    public string Token { get; init; } = null!;
    /// <summary>Required for Multimode Gateway 2 and Aqara Hub E1. Optional for Multimode Gateway.</summary>
    public string Did { get; init; } = "";
    /// <summary>TCP port of the gateway's MQTT broker.</summary>
    public int MqttPort { get; init; } = 1883;
    /// <summary>Optional logger factory used by the gateway and its devices.</summary>
    public ILoggerFactory? LoggerFactory { get; init; }
    /// <summary>Time allowed for a miIO exchange, including retries.</summary>
    public TimeSpan MiioResponseTimeout { get; init; } = TimeSpan.FromSeconds(10);
    /// <summary>Null keeps the default delays of 1, 2, 5, 10, and 30 seconds.</summary>
    public IReadOnlyList<TimeSpan>? ReconnectDelays { get; init; }

    /// <summary>
    /// Whether the gateway repeats the discovery by itself when a report comes from a device it does not know,
    /// for example one paired after <c>DiscoverDevicesAsync</c>. True by default. Starts only after the first successful
    /// discovery, at most once in five minutes and three times for one device.
    /// </summary>
    public bool DiscoverNewDevices { get; init; } = true;
}
