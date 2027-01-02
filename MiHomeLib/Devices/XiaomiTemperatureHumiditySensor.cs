using MiHomeLib.Protocols;
using System;
using System.Globalization;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace MiHomeLib.Devices;

/// <summary>WSDCGQ01LM temperature and humidity sensor, shared by Xiaomi Gateway 2 and Lumi MQTT gateways.</summary>
[ProtocolDeviceModel(DeviceProtocol.XiaomiGateway2, XIAOMI_GATEWAY2_MODEL)]
[ProtocolDeviceModel(DeviceProtocol.LumiMqtt, LUMI_MQTT_MODEL)]
public sealed class XiaomiTemperatureHumiditySensor : LumiBatteryDeviceBase, ITemperatureSensor, IHumiditySensor
{
    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "WSDCGQ01LM";
    /// <summary>Model ID reported by Xiaomi Gateway 2.</summary>
    public const string XIAOMI_GATEWAY2_MODEL = "sensor_ht";
    /// <summary>Model ID reported by Lumi MQTT gateways.</summary>
    public const string LUMI_MQTT_MODEL = "lumi.sensor_ht";

    /// <inheritdoc/>
    public override string DeviceId { get; }
    /// <summary>Short identifier supplied when the device is discovered.</summary>
    public int ShortId { get; }
    /// <inheritdoc/>
    public float Temperature { get; private set; }
    /// <inheritdoc/>
    public float Humidity { get; private set; }

    /// <summary>
    /// Raised on every report of the temperature, even if the value has not changed
    /// </summary>
    public event Func<ValueChange<float>, Task> OnTemperatureChangeAsync = _ => Task.CompletedTask;
    /// <summary>
    /// Raised on every report of the relative humidity, even if the value has not changed
    /// </summary>
    public event Func<ValueChange<float>, Task> OnHumidityChangeAsync = _ => Task.CompletedTask;

    /// <summary>Creates the device with its identifiers and logger factory.</summary>
    public XiaomiTemperatureHumiditySensor(string deviceId, int shortId, ILoggerFactory loggerFactory) : base(loggerFactory)
    {
        DeviceId = deviceId;
        ShortId = shortId;
    }

    internal override bool HasReadableGateway2State => true;

    private protected override void ConfigureProtocolMap(ProtocolDeviceMap map)
    {
        map.XiaomiGateway2("temperature", value => UpdateTemperature(int.Parse(value.ReadString(), CultureInfo.InvariantCulture) / 100f));
        map.XiaomiGateway2("humidity", value => UpdateHumidity(int.Parse(value.ReadString(), CultureInfo.InvariantCulture) / 100f));

        map.LumiMqtt("0.1.85", "temperature",
            value => UpdateTemperature(value.ReadInt32() / 100f),
            value => Temperature = value.GetValue<int>() / 100f,
            value => UpdateIfChanged(Temperature, value.GetValue<int>() / 100f, UpdateTemperature));
        map.LumiMqtt("0.2.85", "humidity",
            value => UpdateHumidity(value.ReadInt32() / 100f),
            value => Humidity = value.GetValue<int>() / 100f,
            value => UpdateIfChanged(Humidity, value.GetValue<int>() / 100f, UpdateHumidity));
        MapBattery(map, InitialBatteryValues.BatteryPercent);
    }

    internal void UpdateTemperature(float value)
    {
        SetAndRaise(nameof(OnTemperatureChangeAsync), Temperature, () => Temperature = value, OnTemperatureChangeAsync);
    }

    internal void UpdateHumidity(float value)
    {
        SetAndRaise(nameof(OnHumidityChangeAsync), Humidity, () => Humidity = value, OnHumidityChangeAsync);
    }





    /// <inheritdoc/>
    public override string ToString()
    {
        var model = Model ?? LUMI_MQTT_MODEL;
        var description =
            $"Device: {MARKET_MODEL} {model} {DeviceId}, Temperature: {Temperature}°C, Humidity: {Humidity}%, ";

        if (IsInitializedFor(DeviceProtocol.LumiMqtt))
            return description + $"BatteryPercent: {BatteryPercent}%";

        if (IsInitializedFor(DeviceProtocol.XiaomiGateway2))
            return description + $"Voltage: {Voltage}V";

        return description.TrimEnd(' ');
    }
}
