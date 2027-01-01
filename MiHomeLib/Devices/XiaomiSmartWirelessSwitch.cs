using MiHomeLib.Protocols;
using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace MiHomeLib.Devices;

/// <summary>WXKG01LM wireless switch shared by Xiaomi Gateway 2 and Lumi MQTT gateways.</summary>
[ProtocolDeviceModel(DeviceProtocol.XiaomiGateway2, XIAOMI_GATEWAY2_MODEL)]
[ProtocolDeviceModel(DeviceProtocol.LumiMqtt, LUMI_MQTT_MODEL)]
public sealed class XiaomiSmartWirelessSwitch : LumiBatteryDeviceBase
{
    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "WXKG01LM";
    /// <summary>Model ID reported by Xiaomi Gateway 2.</summary>
    public const string XIAOMI_GATEWAY2_MODEL = "switch";
    /// <summary>Model ID reported by Lumi MQTT gateways.</summary>
    public const string LUMI_MQTT_MODEL = "lumi.sensor_switch";

    /// <summary>Types of button actions reported by the device.</summary>
    public enum ClickArg
    {
        /// <summary>One click.</summary>
        SingleClick = 1,
        /// <summary>Two clicks in succession.</summary>
        DoubleClick = 2,
        /// <summary>Three clicks in succession.</summary>
        TripleClick = 3,
        /// <summary>Four clicks in succession.</summary>
        QuadrupleClick = 4,
        /// <summary>A multi-click action reported as many clicks.</summary>
        ManyClicks = 128,
        /// <summary>A button was pressed and held.</summary>
        LongPressHold = 16,
        /// <summary>A held button was released.</summary>
        LongPressRelease = 17
    }

    /// <inheritdoc/>
    public override string DeviceId { get; }
    /// <summary>Short identifier supplied when the device is discovered.</summary>
    public int ShortId { get; }
    private string? _status;

    /// <summary>The last recognized click, or null before the first click.</summary>
    public ClickArg? LastClick { get; private set; }

    /// <summary>Raised for each recognized button action, including repeated actions of the same type.</summary>
    public event Func<ClickArg, Task> OnClickAsync = _ => Task.CompletedTask;

    /// <summary>Creates the device with its identifiers and logger factory.</summary>
    public XiaomiSmartWirelessSwitch(string deviceId, int shortId, ILoggerFactory loggerFactory) : base(loggerFactory)
    {
        DeviceId = deviceId;
        ShortId = shortId;
    }

    private protected override void ConfigureProtocolMap(ProtocolDeviceMap map)
    {
        map.XiaomiGateway2("status", value => UpdateStatus(value.ReadString()));

        map.LumiMqtt("13.1.85", value => UpdateClick(value.ReadInt32()));
        MapBattery(map);
    }

    private void UpdateStatus(string status)
    {
        _status = status;
        var click = status switch
        {
            "click" => ClickArg.SingleClick,
            "double_click" => ClickArg.DoubleClick,
            "long_click_press" => ClickArg.LongPressHold,
            "long_click_release" => ClickArg.LongPressRelease,
            _ => (ClickArg?)null
        };

        if (click.HasValue)
            ReportClick(click.Value);
    }

    private void UpdateClick(int value)
    {
        if (Enum.IsDefined(typeof(ClickArg), value))
            ReportClick((ClickArg)value);
    }

    private void ReportClick(ClickArg click)
    {
        LastClick = click;
        RaiseEvent(nameof(OnClickAsync), OnClickAsync, click);
    }





    /// <inheritdoc/>
    public override string ToString()
    {
        var model = Model ?? LUMI_MQTT_MODEL;
        return $"Device: {MARKET_MODEL} {model} {DeviceId}, Voltage: {Voltage}V, " +
        $"BatteryPercent: {BatteryPercent}%, ChipTemperature: {ChipTemperature}°C, " +
        $"LinkQuality: {LinkQuality}";
    }
}
