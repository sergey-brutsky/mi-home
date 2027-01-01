using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiHomeLib.Protocols;

namespace MiHomeLib.Devices;

/// <summary>Opple wireless switch with two buttons, supported by Lumi MQTT gateways.</summary>
[ProtocolDeviceModel(DeviceProtocol.LumiMqtt, LUMI_MQTT_MODEL)]
public sealed class AqaraOppleTwoButtonsWirelessSwitch : AqaraOppleWirelessSwitch
{
    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "WXCJKG11LM";
    /// <summary>Model ID reported by Lumi MQTT gateways.</summary>
    public const string LUMI_MQTT_MODEL = "lumi.remote.b286opcn01";

    private protected override string MarketModel => MARKET_MODEL;
    private protected override string LumiMqttModel => LUMI_MQTT_MODEL;

    /// <summary>Raised for each supported click report from button 1.</summary>
    public event Func<ClickArg, Task> OnButton1ClickAsync = _ => Task.CompletedTask;
    /// <summary>Raised for each supported click report from button 2.</summary>
    public event Func<ClickArg, Task> OnButton2ClickAsync = _ => Task.CompletedTask;

    /// <summary>Creates the device with its identifiers and logger factory.</summary>
    public AqaraOppleTwoButtonsWirelessSwitch(string deviceId, int shortId, ILoggerFactory loggerFactory)
        : base(deviceId, shortId, loggerFactory) { }

    private protected override void ConfigureButtons(ProtocolDeviceMap map)
    {
        map.LumiMqtt("13.1.85", value => RaiseClick(value.ReadInt32(), nameof(OnButton1ClickAsync), OnButton1ClickAsync));
        map.LumiMqtt("13.2.85", value => RaiseClick(value.ReadInt32(), nameof(OnButton2ClickAsync), OnButton2ClickAsync));
    }
}
