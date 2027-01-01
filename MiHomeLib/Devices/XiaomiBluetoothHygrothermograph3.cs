using MiHomeLib.Protocols;
// Support for this device has been partially implemented on top of https://home.miot-spec.com/spec/miaomiaoce.sensor_ht.t9
using System;
using System.Globalization;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace MiHomeLib.Devices;

/// <summary>
/// Xiaomi TH Sensor 3 (MJWSD05MMC)
/// </summary>
[ProtocolDeviceModel(DeviceProtocol.LumiBle, MODEL, PDID)]
public sealed class XiaomiBluetoothHygrothermograph3 : ProtocolMappedDeviceBase, IProtocolMappedBleDevice, ITemperatureSensor, IHumiditySensor, IBatteryPowered
{
    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "MJWSD05MMC";
    /// <summary>Model ID of the device.</summary>
    public const string MODEL = "miaomiaoce.sensor_ht.t9";
    /// <summary>Product ID used in gateway discovery.</summary>
    public const int PDID = 10290;
    private const int SENSOR_SIID = 3;
    private const int TEMPERATURE_PIID = 1001;
    private const int HUMIDITY_PIID = 1002;
    private const int BATTERY_SIID = 2;
    private const int BATTERY_PIID = 1003;

    private bool _hasTemperatureReport;
    private bool _hasHumidityReport;
    private bool _hasBatteryReport;

    /// <inheritdoc/>
    public override string DeviceId { get; }
    /// <summary>MAC address supplied by discovery, or null until known.</summary>
    public string? Mac { get; private set; }

    /// <summary>Creates the device with its identifier and logger factory.</summary>
    public XiaomiBluetoothHygrothermograph3(string deviceId, ILoggerFactory loggerFactory) : base(loggerFactory)
    {
        DeviceId = deviceId;
    }

    void IProtocolMappedBleDevice.SetMacAddress(string mac) => Mac = mac;

    private protected override void ConfigureProtocolMap(ProtocolDeviceMap map)
    {
        map.LumiBleMiSpec(BATTERY_SIID, BATTERY_PIID, value =>
        {
            if (!byte.TryParse(value.ToString(), out var result)) return;

            SetAndRaise(nameof(OnBatteryPercentChangeAsync), BatteryPercent, () =>
            {
                BatteryPercent = result;
                _hasBatteryReport = true;
                return BatteryPercent;
            }, OnBatteryPercentChangeAsync);
        });

        map.LumiBleMiSpec(SENSOR_SIID, TEMPERATURE_PIID, value =>
        {
            if (!float.TryParse(value.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var result)) return;

            SetAndRaise(nameof(OnTemperatureChangeAsync), Temperature, () =>
            {
                Temperature = result;
                _hasTemperatureReport = true;
                return Temperature;
            }, OnTemperatureChangeAsync);
        });

        map.LumiBleMiSpec(SENSOR_SIID, HUMIDITY_PIID, value =>
        {
            if (!byte.TryParse(value.ToString(), out var result)) return;

            SetAndRaise(nameof(OnHumidityChangeAsync), Humidity, () =>
            {
                Humidity = result;
                _hasHumidityReport = true;
                return Humidity;
            }, OnHumidityChangeAsync);
        });
    }

    /// <inheritdoc/>
    public float Temperature { get; private set; }
    /// <summary>Most recently reported relative humidity in percent.</summary>
    public byte Humidity { get; private set; }
    /// <inheritdoc/>
    public byte BatteryPercent { get; private set; }
    float IHumiditySensor.Humidity => Humidity;

    /// <summary>
    /// Raised on every report, including unchanged values
    /// </summary>
    public event Func<ValueChange<float>, Task> OnTemperatureChangeAsync = (_) => Task.CompletedTask;

    /// <summary>
    /// Raised on every report, including unchanged values
    /// </summary>
    public event Func<ValueChange<byte>, Task> OnHumidityChangeAsync = (_) => Task.CompletedTask;

    /// <summary>
    /// Raised on every report, including unchanged values
    /// </summary>
    public event Func<ValueChange<byte>, Task> OnBatteryPercentChangeAsync = (_) => Task.CompletedTask;

    /// <inheritdoc/>
    public override string ToString()
    {
        var temperature = _hasTemperatureReport ? $"{Temperature}°C" : "Unknown";
        var humidity = _hasHumidityReport ? $"{Humidity}%" : "Unknown";
        var battery = _hasBatteryReport ? $"{BatteryPercent}%" : "Unknown";
        return GetBaseInfo(MARKET_MODEL, MODEL) + $"Mac: {Mac}, " +
               $"Temperature: {temperature}, Humidity: {humidity}, Battery Percent: {battery}";
    }
}
