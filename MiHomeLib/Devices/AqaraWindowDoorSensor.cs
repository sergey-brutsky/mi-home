using MiHomeLib.Protocols;
using MiHomeLib.Devices.Timing;
using System;
using Microsoft.Extensions.Logging;

namespace MiHomeLib.Devices;

/// <summary>MCCGQ11LM window and door sensor shared by Xiaomi Gateway 2 and Lumi MQTT gateways.</summary>
[ProtocolDeviceModel(DeviceProtocol.XiaomiGateway2, XIAOMI_GATEWAY2_MODEL)]
[ProtocolDeviceModel(DeviceProtocol.LumiMqtt, LUMI_MQTT_MODEL)]
public sealed class AqaraWindowDoorSensor : WindowDoorSensorBase
{
    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "MCCGQ11LM";
    /// <summary>Model ID reported by Xiaomi Gateway 2.</summary>
    public const string XIAOMI_GATEWAY2_MODEL = "sensor_magnet.aq2";
    /// <summary>Model ID reported by Lumi MQTT gateways.</summary>
    public const string LUMI_MQTT_MODEL = "lumi.sensor_magnet.aq2";

    /// <summary>Creates the device with its identifiers and logger factory.</summary>
    public AqaraWindowDoorSensor(string deviceId, int shortId, ILoggerFactory loggerFactory)
        : this(deviceId, shortId, loggerFactory, new SimpleTimer(TimeSpan.FromMinutes(1)), new SimpleTimer(TimeSpan.FromMinutes(5))) { }

    internal AqaraWindowDoorSensor(string deviceId, int shortId, ILoggerFactory loggerFactory, ITimer oneMinuteTimer, ITimer fiveMinutesTimer)
        : base(deviceId, shortId, loggerFactory, oneMinuteTimer, fiveMinutesTimer) { }

    private protected override string MarketModel => MARKET_MODEL;
    private protected override string XiaomiGateway2Model => XIAOMI_GATEWAY2_MODEL;
    private protected override string LumiMqttModel => LUMI_MQTT_MODEL;
}
