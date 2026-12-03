// Partial support for this device has been implemented on top of https://home.miot-spec.com/spec/lumi.gateway.mcn001
// Your contributions are appreciated
using Microsoft.Extensions.Logging;
using System;
using MiHomeLib.MiioDevices;


namespace MiHomeLib.MqttGateway;

/// <summary>
/// Xiaomi Multimode Gateway 2 (China) DMWG03LM
/// </summary>
public sealed class MultimodeGateway2China : MultimodeGateway2Base
{
    public const string MARKET_MODEL = "DMWG03LM";
    public const string MODEL = "lumi.gateway.mcn001";

    /// <summary>Creates a gateway with default connection settings.</summary>
    public MultimodeGateway2China(string ip, string token, string did) : base(ip, token, did, 1883, "~ # ", null, null, null) { }

    /// <summary>Creates a gateway and connects to miIO and MQTT in 3.x. From 4.0, connection is deferred until needed.</summary>
    public MultimodeGateway2China(MqttGatewayOptions options) : base(options, "~ # ") { }


    
    public override string ToString() => $"Model: {MARKET_MODEL} {MODEL}";
}
