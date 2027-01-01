using MiHomeLib.Protocols;
using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace MiHomeLib.Devices;

/// <summary>Common state and protocol mapping for Aqara Opple wireless switches.</summary>
public abstract class AqaraOppleWirelessSwitch : LumiBatteryDeviceBase
{
    /// <summary>Types of button actions reported by the device.</summary>
    public enum ClickArg
    {
        /// <summary>One click.</summary>
        SingleClick = 1,
        /// <summary>Two clicks in succession.</summary>
        DoubleClick = 2,
        /// <summary>Three clicks in succession.</summary>
        TripleClick = 3,
        /// <summary>A button was pressed and held.</summary>
        LongPressHold = 16,
        /// <summary>A held button was released.</summary>
        LongPressRelease = 17,
    }

    /// <inheritdoc/>
    public override string DeviceId { get; }
    /// <summary>Short identifier supplied when the device is discovered.</summary>
    public int ShortId { get; }


    private protected AqaraOppleWirelessSwitch(string deviceId, int shortId, ILoggerFactory loggerFactory) : base(loggerFactory)
    {
        DeviceId = deviceId;
        ShortId = shortId;
    }

    private protected abstract string MarketModel { get; }
    private protected abstract string LumiMqttModel { get; }
    private protected abstract void ConfigureButtons(ProtocolDeviceMap map);

    private protected sealed override void ConfigureProtocolMap(ProtocolDeviceMap map)
    {
        ConfigureButtons(map);
        MapBattery(map, gateway2Voltage: false);
    }

    private protected void RaiseClick(int value, string eventName, Func<ClickArg, Task> handler)
    {
        if (Enum.IsDefined(typeof(ClickArg), value))
            RaiseEvent(eventName, handler, (ClickArg)value); // device-event: event name supplied by caller
        else
            _logger.Log(LevelForUnsupportedValue($"{eventName}:{value}"), "Click code '{Code}' is not supported yet.", value);
    }





    /// <inheritdoc/>
    public override string ToString() =>
        $"Device: {MarketModel} {LumiMqttModel} {DeviceId}, Voltage: {Voltage}V, " +
        $"BatteryPercent: {BatteryPercent}%, ChipTemperature: {ChipTemperature}°C, LinkQuality: {LinkQuality}";
}
