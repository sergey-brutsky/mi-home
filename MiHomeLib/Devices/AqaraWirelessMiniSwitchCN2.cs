using MiHomeLib.Protocols;
using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace MiHomeLib.Devices;

/// <summary>
/// WXKG20LM E1 lumi.remote.acn007 wireless mini switch (CN revision)
/// </summary>
[ProtocolDeviceModel(DeviceProtocol.LumiMqtt, LUMI_MQTT_MODEL)]
public sealed class AqaraWirelessMiniSwitchCN2 : ProtocolMappedDeviceBase
{
    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "WXKG20LM";
    /// <summary>Model ID reported by Lumi MQTT gateways.</summary>
    public const string LUMI_MQTT_MODEL = "lumi.remote.acn007";
    private const int CLICK_SIID = 2; // click
    private const int BATTERY_SIID = 3; // battery & percentage
    private const int BATTERY_STATUS_PIID = 1; // state
    private const int BATTERY_VOLTAGE_PIID = 2; // voltage

    /// <summary>Types of button actions reported by the device.</summary>
    public enum ClickArg
    {
        /// <summary>One click.</summary>
        SingleClick = 1,
        /// <summary>Two clicks in succession.</summary>
        DoubleClick = 2,
        /// <summary>A long press was reported.</summary>
        LongPressClick = 3 // press & hold more than 3 seconds
    }

    /// <summary>Battery states reported by the switch.</summary>
    public enum BatteryStatusType
    {
        /// <summary>No recognized state has been reported.</summary>
        Unknown = 0,
        /// <summary>The battery status is normal.</summary>
        Normal = 1,
        /// <summary>The switch reports a low battery.</summary>
        LowBattery = 2
    }

    /// <inheritdoc/>
    public override string DeviceId { get; }
    /// <summary>Short identifier supplied when the device is discovered.</summary>
    public int ShortId { get; }
    /// <summary>Battery voltage in volts; 0 until the first report.</summary>
    public float Voltage { get; private set; }
    /// <summary>Unknown until the first recognized battery status report.</summary>
    public BatteryStatusType BatteryStatus { get; private set; } = BatteryStatusType.Unknown;

    /// <summary>Creates the device with its identifiers and logger factory.</summary>
    public AqaraWirelessMiniSwitchCN2(string deviceId, int shortId, ILoggerFactory loggerFactory) : base(loggerFactory)
    {
        DeviceId = deviceId;
        ShortId = shortId;
    }

    private protected override void ConfigureProtocolMap(ProtocolDeviceMap map)
    {
        map.LumiMqttMiSpecEvent(CLICK_SIID, 1, _ => RaiseEvent(nameof(OnClickAsync), OnClickAsync, ClickArg.SingleClick));
        map.LumiMqttMiSpecEvent(CLICK_SIID, 2, _ => RaiseEvent(nameof(OnClickAsync), OnClickAsync, ClickArg.DoubleClick));
        map.LumiMqttMiSpecEvent(CLICK_SIID, 3, _ => RaiseEvent(nameof(OnClickAsync), OnClickAsync, ClickArg.LongPressClick));
        map.LumiMqttMiSpec(BATTERY_SIID, BATTERY_VOLTAGE_PIID,
            value => SetAndRaise(nameof(OnVoltageChangeAsync), Voltage, () => Voltage = value.ReadInt32() / 1000f, OnVoltageChangeAsync));
        map.LumiMqttMiSpec(BATTERY_SIID, BATTERY_STATUS_PIID, value => UpdateBatteryStatus(value.ReadInt32()));
    }

    /// <summary>
    /// Value of click type passed as a parameter
    /// </summary>
    public event Func<ClickArg, Task> OnClickAsync = (_) => Task.CompletedTask;

    /// <summary>
    /// Raised on every voltage report, including unchanged values.
    /// </summary>
    public event Func<ValueChange<float>, Task> OnVoltageChangeAsync = (_) => Task.CompletedTask;

    /// <summary>
    /// Raised on every battery status report.
    /// </summary>
    public event Func<ValueChange<BatteryStatusType>, Task> OnBatteryStatusAsync = (_) => Task.CompletedTask;

    private void UpdateBatteryStatus(int code)
    {
        var status = Enum.IsDefined(typeof(BatteryStatusType), code) ? (BatteryStatusType)code : BatteryStatusType.Unknown;
        SetAndRaise(nameof(OnBatteryStatusAsync), BatteryStatus, () => BatteryStatus = status, OnBatteryStatusAsync);
    }

    /// <inheritdoc/>
    public override string ToString() => GetBaseInfo(MARKET_MODEL, LUMI_MQTT_MODEL) + $"Voltage: {Voltage}V, BatteryStatus: {BatteryStatus}";
}
