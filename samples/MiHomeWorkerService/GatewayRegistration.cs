using System.Collections.Generic;
using MiHomeLib;

namespace MiHomeWorkerService;

public enum GatewayKind
{
    XiaomiGateway2,
    MultimodeGateway,
    MultimodeGateway2China,
    MultimodeGateway2Global,
    AqaraHubE1China,
}

/// <summary>
/// One entry of the "MiHome:Gateways" array. The connection settings are the library option
/// objects, so the configuration binds directly to their properties.
/// </summary>
public sealed class GatewayRegistration
{
    public string Name { get; set; } = "";
    public GatewayKind Kind { get; set; }
    public Gateway2Options Gateway2 { get; set; } = new();
    public MqttGatewayOptions Mqtt { get; set; } = new();
}

public sealed class MiHomeOptions
{
    public List<GatewayRegistration> Gateways { get; set; } = new();
}
