using MiHomeLib.Protocols;
using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace MiHomeLib.Devices;

/// <summary>SJCGQ11LM water leak sensor shared by Xiaomi Gateway 2 and Lumi MQTT gateways.</summary>
[ProtocolDeviceModel(DeviceProtocol.XiaomiGateway2, XIAOMI_GATEWAY2_MODEL)]
[ProtocolDeviceModel(DeviceProtocol.LumiMqtt, LUMI_MQTT_MODEL)]
public sealed class AqaraWaterLeakSensor : LumiBatteryDeviceBase
{
    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "SJCGQ11LM";
    /// <summary>Model ID reported by Xiaomi Gateway 2.</summary>
    public const string XIAOMI_GATEWAY2_MODEL = "sensor_wleak.aq1";
    /// <summary>Model ID reported by Lumi MQTT gateways.</summary>
    public const string LUMI_MQTT_MODEL = "lumi.sensor_wleak.aq1";

    /// <inheritdoc/>
    public override string DeviceId { get; }
    /// <summary>Short identifier supplied when the device is discovered.</summary>
    public int ShortId { get; }
    /// <summary>Whether the latest moisture report indicates a leak.</summary>
    public bool Moisture { get; private set; }

    /// <summary>True after the first moisture report; until then <see cref="Moisture"/> is false by default.</summary>
    public bool HasKnownState { get; private set; }

    /// <summary>
    /// Raised when the leak state is reported; <c>true</c> means a leak is detected
    /// </summary>
    public event Func<ValueChange<bool>, Task> OnMoistureChangeAsync = _ => Task.CompletedTask;

    /// <summary>Creates the device with its identifiers and logger factory.</summary>
    public AqaraWaterLeakSensor(string deviceId, int shortId, ILoggerFactory loggerFactory) : base(loggerFactory)
    {
        DeviceId = deviceId;
        ShortId = shortId;
    }

    internal override bool HasReadableGateway2State => true;

    private protected override void ConfigureProtocolMap(ProtocolDeviceMap map)
    {
        map.XiaomiGateway2("status", UpdateGateway2Status);

        map.LumiMqtt("3.1.85", value => UpdateMoisture(value.ReadInt32() == 1));
        MapBattery(map);
    }

    private void UpdateGateway2Status(System.Text.Json.JsonElement value)
    {
        switch (value.ReadString())
        {
            case "leak":
                UpdateMoisture(true);
                break;
            case "no_leak":
                UpdateMoisture(false);
                break;
        }
    }

    private void UpdateMoisture(bool value)
    {
        SetAndRaise(nameof(OnMoistureChangeAsync), Moisture, () =>
        {
            Moisture = value;
            HasKnownState = true;
            return value;
        }, OnMoistureChangeAsync);
    }





    /// <inheritdoc/>
    public override string ToString()
    {
        var model = Model ?? LUMI_MQTT_MODEL;
        var description = $"Device: {MARKET_MODEL} {model} {DeviceId}, Moisture: {Moisture}, ";
        if (IsInitializedFor(DeviceProtocol.XiaomiGateway2))
            return description + $"Voltage: {Voltage}V";

        if (IsInitializedFor(DeviceProtocol.LumiMqtt))
            return description +
                   $"Voltage: {Voltage}V, BatteryPercent: {BatteryPercent}%, " +
                   $"LinkQuality: {LinkQuality}, ChipTemperature: {ChipTemperature}°C";

        return description.TrimEnd(',', ' ');
    }
}
