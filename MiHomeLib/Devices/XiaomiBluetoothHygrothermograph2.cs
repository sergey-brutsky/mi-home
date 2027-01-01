using MiHomeLib.Protocols;
using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace MiHomeLib.Devices;

/// <summary>LYWSD03MMC BLE temperature and humidity sensor used by Lumi MQTT gateways.</summary>
[ProtocolDeviceModel(DeviceProtocol.LumiBle, MODEL, PDID)]
public sealed class XiaomiBluetoothHygrothermograph2(string deviceId, ILoggerFactory loggerFactory) : ProtocolMappedDeviceBase(loggerFactory), IProtocolMappedBleDevice, ITemperatureSensor, IHumiditySensor, IBatteryPowered
{
    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "LYWSD03MMC";
    /// <summary>Model ID of the device.</summary>
    public const string MODEL = "miaomiaoce.sensor_ht";
    /// <summary>Product ID used in gateway discovery.</summary>
    public const int PDID = 1371;

    private bool _hasTemperatureReport;
    private bool _hasHumidityReport;
    private bool _hasBatteryReport;

    /// <inheritdoc/>
    public override string DeviceId { get; } = deviceId;
    /// <summary>MAC address supplied by discovery, or null until known.</summary>
    public string? Mac { get; private set; }
    /// <inheritdoc/>
    public float Temperature { get; private set; }
    /// <inheritdoc/>
    public float Humidity { get; private set; }
    /// <inheritdoc/>
    public byte BatteryPercent { get; private set; }

    /// <summary>
    /// Raised on every report of the temperature, even if the value has not changed
    /// </summary>
    public event Func<ValueChange<float>, Task> OnTemperatureChangeAsync = _ => Task.CompletedTask;
    /// <summary>
    /// Raised on every report of the relative humidity, even if the value has not changed
    /// </summary>
    public event Func<ValueChange<float>, Task> OnHumidityChangeAsync = _ => Task.CompletedTask;
    /// <summary>
    /// Raised on every report of the battery percent, even if the value has not changed
    /// </summary>
    public event Func<ValueChange<byte>, Task> OnBatteryPercentChangeAsync = _ => Task.CompletedTask;

    void IProtocolMappedBleDevice.SetMacAddress(string mac) => Mac = mac;

    private protected override void ConfigureProtocolMap(ProtocolDeviceMap map)
    {
        map.LumiBle(4100, value => SetAndRaise(nameof(OnTemperatureChangeAsync), Temperature, () =>
        {
            Temperature = BleValueDecoder.DecodeSignedTenths(value.ReadString());
            _hasTemperatureReport = true;
            return Temperature;
        }, OnTemperatureChangeAsync));
        map.LumiBle(4102, value => SetAndRaise(nameof(OnHumidityChangeAsync), Humidity, () =>
        {
            Humidity = BleValueDecoder.DecodeSignedTenths(value.ReadString());
            _hasHumidityReport = true;
            return Humidity;
        }, OnHumidityChangeAsync));
        map.LumiBle(4106, value => SetAndRaise(nameof(OnBatteryPercentChangeAsync), BatteryPercent, () =>
        {
            BatteryPercent = BleValueDecoder.DecodeByte(value.ReadString(), "a battery value");
            _hasBatteryReport = true;
            return BatteryPercent;
        }, OnBatteryPercentChangeAsync));
    }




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
