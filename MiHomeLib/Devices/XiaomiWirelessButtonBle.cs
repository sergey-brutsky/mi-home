using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiHomeLib.Protocols;

namespace MiHomeLib.Devices;

/// <summary>Xiaomi XMWXKG01LM wireless button for Lumi BLE gateways.</summary>
[ProtocolDeviceModel(DeviceProtocol.LumiBle, MODEL, PDID)]
public sealed class XiaomiWirelessButtonBle(string deviceId, ILoggerFactory loggerFactory)
    : ProtocolMappedDeviceBase(loggerFactory), IProtocolMappedBleDevice, IBatteryPowered
{
    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "XMWXKG01LM";
    /// <summary>Model ID of the device.</summary>
    public const string MODEL = "lumi.remote.mcn001";
    /// <summary>Product ID used in gateway discovery.</summary>
    public const int PDID = 9095;

    /// <summary>Types of button actions reported by the device.</summary>
    public enum ClickArg
    {
        /// <summary>One click.</summary>
        SingleClick = 1012,
        /// <summary>Two clicks in succession.</summary>
        DoubleClick = 1013,
        /// <summary>A long press was reported.</summary>
        LongPressClick = 1014
    }

    private bool _hasBatteryReport;

    /// <inheritdoc/>
    public override string DeviceId { get; } = deviceId;
    /// <summary>MAC address supplied by discovery, or null until known.</summary>
    public string? Mac { get; private set; }
    /// <inheritdoc/>
    public byte BatteryPercent { get; private set; }

    /// <summary>The last recognized click, or null until the first click.</summary>
    public ClickArg? LastClick { get; private set; }

    /// <summary>Raised for each recognized button action, including repeated actions of the same type.</summary>
    public event Func<ClickArg, Task> OnClickAsync = _ => Task.CompletedTask;

    /// <summary>Raised on every valid battery report, including unchanged values.</summary>
    public event Func<ValueChange<byte>, Task> OnBatteryPercentChangeAsync = _ => Task.CompletedTask;

    void IProtocolMappedBleDevice.SetMacAddress(string mac) => Mac = mac;

    private protected override void ConfigureProtocolMap(ProtocolDeviceMap map)
    {
        map.LumiBleMiSpecEvent(3, (int)ClickArg.SingleClick, _ => ReportClick(ClickArg.SingleClick));
        map.LumiBleMiSpecEvent(3, (int)ClickArg.DoubleClick, _ => ReportClick(ClickArg.DoubleClick));
        map.LumiBleMiSpecEvent(3, (int)ClickArg.LongPressClick, _ => ReportClick(ClickArg.LongPressClick));
        map.LumiBleMiSpec(2, 1003, value =>
        {
            if (byte.TryParse(value.ToString(), out var battery)) ReportBattery(battery);
        });
    }

    private void ReportClick(ClickArg click)
    {
        LastClick = click;
        RaiseEvent(nameof(OnClickAsync), OnClickAsync, click);
    }

    private void ReportBattery(byte battery)
    {
        if (battery > 100) return;
        SetAndRaise(nameof(OnBatteryPercentChangeAsync), BatteryPercent, () =>
        {
            BatteryPercent = battery;
            _hasBatteryReport = true;
            return BatteryPercent;
        }, OnBatteryPercentChangeAsync);
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        var battery = _hasBatteryReport ? $"{BatteryPercent}%" : "Unknown";
        return GetBaseInfo(MARKET_MODEL, MODEL) + $"Mac: {Mac}, Battery Percent: {battery}";
    }
}
