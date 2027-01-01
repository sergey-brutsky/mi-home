using MiHomeLib.Protocols;
// Support for this device has been partially implemented on top of https://home.miot-spec.com/spec/090615.remote.btsw1
using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace MiHomeLib.Devices;

/// <summary>
/// PTX_YK1_QMIMB PTX Wireless Switch (Bluetooth version) BLE 5.0
/// </summary>
[ProtocolDeviceModel(DeviceProtocol.LumiBle, MODEL, PDID)]
public sealed class PtxWirelessSwitchBle : ProtocolMappedDeviceBase, IProtocolMappedBleDevice
{
    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "PTX-YK1-QMIMB";
    /// <summary>Model ID of the device.</summary>
    public const string MODEL = "090615.remote.btsw1";
    /// <summary>Product ID used in gateway discovery.</summary>
    public const int PDID = 14523;

    /// <summary>Types of button actions reported by the device.</summary>
    public enum ClickArg
    {
        /// <summary>One click.</summary>
        SingleClick = 1012,
        /// <summary>Two clicks in succession.</summary>
        DoubleClick = 1013,
        /// <summary>A long press was reported.</summary>
        LongPressClick = 1014, // press & hold more than 5 seconds
    }

    private const int CLICK_SIID = 2;
    
    // low battery event, only event
    // unfortunately percentage is not available for this device :(
    private const int LOW_BATTERY_SIID = 3; 

    /// <inheritdoc/>
    public override string DeviceId { get; }
    /// <summary>MAC address supplied by discovery, or null until known.</summary>
    public string? Mac { get; private set; }

    /// <summary>Creates the device with its identifier and logger factory.</summary>
    public PtxWirelessSwitchBle(string deviceId, ILoggerFactory loggerFactory) : base(loggerFactory)
    {
        DeviceId = deviceId;
    }

    void IProtocolMappedBleDevice.SetMacAddress(string mac) => Mac = mac;

    private protected override void ConfigureProtocolMap(ProtocolDeviceMap map)
    {
        map.LumiBleMiSpecEvent(CLICK_SIID, (int)ClickArg.SingleClick, _ => RaiseEvent(nameof(OnClickAsync), OnClickAsync, ClickArg.SingleClick));
        map.LumiBleMiSpecEvent(CLICK_SIID, (int)ClickArg.DoubleClick, _ => RaiseEvent(nameof(OnClickAsync), OnClickAsync, ClickArg.DoubleClick));
        map.LumiBleMiSpecEvent(CLICK_SIID, (int)ClickArg.LongPressClick, _ => RaiseEvent(nameof(OnClickAsync), OnClickAsync, ClickArg.LongPressClick));
        // Preserve the existing service-level interpretation until real logs identify its event IDs.
        map.LumiBleMiSpecServiceEvent(LOW_BATTERY_SIID, _ => RaiseEvent(nameof(OnLowBatteryAsync), OnLowBatteryAsync));
    }
    /// <summary>
    /// Value of click type passed as a parameter
    /// </summary>
    public event Func<ClickArg, Task> OnClickAsync = (_) => Task.CompletedTask;
    
    /// <summary>
    /// Low battery event
    /// </summary>
    public event Func<Task> OnLowBatteryAsync = () => Task.CompletedTask;

    /// <inheritdoc/>
    public override string ToString() => GetBaseInfo(MARKET_MODEL, MODEL) + $"Mac: {Mac}";
}
