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
    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "DMWG03LM";
    /// <summary>Model ID reported by the gateway.</summary>
    public const string MODEL = "lumi.gateway.mcn001";

    /// <summary>Creates a gateway with default connection settings.</summary>
    public MultimodeGateway2China(string ip, string token, string did) : base(ip, token, did, 1883, "~ # ", null, null, null) { }

    /// <summary>Creates a gateway with the supplied settings. The constructor makes no network requests; the connection is opened by ConnectAsync or by the first call that needs it.</summary>
    public MultimodeGateway2China(MqttGatewayOptions options) : base(options, "~ # ") { }


    
    /// <inheritdoc/>
    public override string ToString() => $"Model: {MARKET_MODEL} {MODEL}";
}
