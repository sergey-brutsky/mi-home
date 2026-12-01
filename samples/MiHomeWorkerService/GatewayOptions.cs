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

public sealed class GatewayOptions
{
    public string Name { get; set; }
    public GatewayKind Kind { get; set; }
    public Gateway2Options Gateway2 { get; set; } = new();
    public MqttGatewayOptions Mqtt { get; set; } = new();
}

public sealed class MiHomeOptions
{
    public List<GatewayOptions> Gateways { get; set; } = new();
}
