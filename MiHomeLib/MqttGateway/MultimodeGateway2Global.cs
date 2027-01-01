// Partial support for this device has been implemented on top of https://home.miot-spec.com/spec/lumi.gateway.mgl001
// Your contributions are appreciated
using Microsoft.Extensions.Logging;
using System;
using MiHomeLib.MiioDevices;


namespace MiHomeLib.MqttGateway;

/// <summary>
/// Xiaomi Multimode Gateway 2 (Global) ZNDMWG04LM
/// </summary>
public sealed class MultimodeGateway2Global : MultimodeGateway2Base
{
    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "ZNDMWG04LM";
    /// <summary>Model ID reported by the gateway.</summary>
    public const string MODEL = "lumi.gateway.mgl001";

    /// <summary>Creates a gateway with default connection settings.</summary>
    public MultimodeGateway2Global(string ip, string token, string did) : base(ip, token, did, 1883, "/ # ", null, null, null) { }

    /// <summary>Creates a gateway with the supplied settings. The constructor makes no network requests; the connection is opened by ConnectAsync or by the first call that needs it.</summary>
    public MultimodeGateway2Global(MqttGatewayOptions options) : base(options, "/ # ") { }


    
    /// <inheritdoc/>
    public override string ToString() => $"Model: {MARKET_MODEL} {MODEL}";
}
