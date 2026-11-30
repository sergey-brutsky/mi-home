using System;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiHomeLib.Helpers;
using MiHomeLib.MiioDevices.Internal;
using MiHomeLib.MqttGateway;
using MiHomeLib.Protocols;

namespace MiHomeLib.Devices;

/// <summary>
/// Xiaomi Mesh double wall switch DHKG02ZM (also marked DHKG02CM).
/// </summary>
[ProtocolDeviceModel(DeviceProtocol.LumiMesh, MODEL, PDID)]
public sealed class XiaomiMeshWallSwitchDoubleOpen : ProtocolMappedDeviceBase, IProtocolMappedMeshDevice
{
    public const string MARKET_MODEL = "DHKG02ZM";
    public const string MODEL = "zimi.switch.dhkg02";
    public const int PDID = 1946;

    private const int LEFT_SWITCH_SIID = 2;
    private const int RIGHT_SWITCH_SIID = 3;
    private const int ON_PIID = 1;
    private const int MODE_PIID = 2;
    private const int TOGGLE_SIID = 6;
    private const int LEFT_TOGGLE_PIID = 1;
    private const int RIGHT_TOGGLE_PIID = 2;
    private const int TOGGLE_ON_VALUE = 1;
    private const int POWER_CHANGE_SIID = 7;
    private const int POWER_CHANGE_PIID = 1;
    private const int CLICK_SIID = 5;
    private const int LEFT_CLICK_SIID = 8;
    private const int RIGHT_CLICK_SIID = 9;
    private const int CLICK_EIID = 1;
    private const int INDICATOR_SIID = 10;
    private const int INDICATOR_PIID = 1;

    private IMqttTransport _mqttTransport;

    public override string DeviceId { get; }
    public string Mac { get; private set; }

    /// <summary>Left channel state, updated when the gateway reports the property.</summary>
    public bool IsTurnedOnLeft { get; private set; }

    /// <summary>Right channel state, updated when the gateway reports the property.</summary>
    public bool IsTurnedOnRight { get; private set; }

    /// <summary>Raised on every left-channel state report; passes the previous state.</summary>
    public event Func<bool, Task> OnStateChangeLeftAsync = _ => Task.CompletedTask;

    /// <summary>Raised on every right-channel state report; passes the previous state.</summary>
    public event Func<bool, Task> OnStateChangeRightAsync = _ => Task.CompletedTask;

    /// <summary>Raised for the device-level click event.</summary>
    public event Func<Task> OnClickAsync = () => Task.CompletedTask;

    /// <summary>Raised when the left physical button is clicked.</summary>
    public event Func<Task> OnLeftClickAsync = () => Task.CompletedTask;

    /// <summary>Raised when the right physical button is clicked.</summary>
    public event Func<Task> OnRightClickAsync = () => Task.CompletedTask;

    /// <summary>Indicator light state, updated when the gateway reports the property.</summary>
    public bool IsIndicatorLightEnabled { get; private set; }

    /// <summary>Raised on every indicator-light report; passes the previous state.</summary>
    public event Func<bool, Task> OnIndicatorLightChangeAsync = _ => Task.CompletedTask;

    public XiaomiMeshWallSwitchDoubleOpen(string deviceId, ILoggerFactory loggerFactory) : base(loggerFactory)
    {
        DeviceId = deviceId;
    }

    void IProtocolMappedBleDevice.SetMacAddress(string mac) => Mac = mac;
    void IProtocolMappedManageableDevice.SetMqttTransport(IMqttTransport mqttTransport) => _mqttTransport = mqttTransport;

    private protected override void ConfigureProtocolMap(ProtocolDeviceMap map)
    {
        map.LumiMeshMiSpec(LEFT_SWITCH_SIID, ON_PIID,
            value => SetAndRaise(nameof(OnStateChangeLeftAsync), IsTurnedOnLeft,
                () => IsTurnedOnLeft = value.ReadBoolean(), OnStateChangeLeftAsync));
        map.LumiMeshMiSpec(RIGHT_SWITCH_SIID, ON_PIID,
            value => SetAndRaise(nameof(OnStateChangeRightAsync), IsTurnedOnRight,
                () => IsTurnedOnRight = value.ReadBoolean(), OnStateChangeRightAsync));
        map.LumiMeshMiSpec(LEFT_SWITCH_SIID, MODE_PIID, _ => { });
        map.LumiMeshMiSpec(RIGHT_SWITCH_SIID, MODE_PIID, _ => { });
        map.LumiMeshMiSpec(INDICATOR_SIID, INDICATOR_PIID,
            value => SetAndRaise(nameof(OnIndicatorLightChangeAsync), IsIndicatorLightEnabled,
                () => IsIndicatorLightEnabled = value.ReadBoolean(), OnIndicatorLightChangeAsync));
        map.LumiMeshMiSpecEvent(CLICK_SIID, CLICK_EIID, _ => RaiseEvent(nameof(OnClickAsync), OnClickAsync));
        map.LumiMeshMiSpecEvent(LEFT_CLICK_SIID, CLICK_EIID, _ => RaiseEvent(nameof(OnLeftClickAsync), OnLeftClickAsync));
        map.LumiMeshMiSpecEvent(RIGHT_CLICK_SIID, CLICK_EIID, _ => RaiseEvent(nameof(OnRightClickAsync), OnRightClickAsync));
    }

    public enum WirelessMode
    {
        WiredAndWireless = 0,
        WirelessOnly = 1,
    }

    public enum PowerChangeValue
    {
        Value15 = 0,
        Value20 = 1,
        Value25 = 2,
    }

    [Obsolete("Use TurnOnLeftAsync. Synchronous methods will be removed in 4.0; from synchronous code call TurnOnLeftAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public void TurnOnLeft() => RunSync(TurnOnLeftAsync);
    public Task TurnOnLeftAsync() => SetChannelAsync(LEFT_SWITCH_SIID, ON_PIID, true);

    [Obsolete("Use TurnOffLeftAsync. Synchronous methods will be removed in 4.0; from synchronous code call TurnOffLeftAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public void TurnOffLeft() => RunSync(TurnOffLeftAsync);
    public Task TurnOffLeftAsync() => SetChannelAsync(LEFT_SWITCH_SIID, ON_PIID, false);

    [Obsolete("Use TurnOnRightAsync. Synchronous methods will be removed in 4.0; from synchronous code call TurnOnRightAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public void TurnOnRight() => RunSync(TurnOnRightAsync);
    public Task TurnOnRightAsync() => SetChannelAsync(RIGHT_SWITCH_SIID, ON_PIID, true);

    [Obsolete("Use TurnOffRightAsync. Synchronous methods will be removed in 4.0; from synchronous code call TurnOffRightAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public void TurnOffRight() => RunSync(TurnOffRightAsync);
    public Task TurnOffRightAsync() => SetChannelAsync(RIGHT_SWITCH_SIID, ON_PIID, false);

    [Obsolete("Use ToggleLeftAsync. Synchronous methods will be removed in 4.0; from synchronous code call ToggleLeftAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public void ToggleLeft() => RunSync(ToggleLeftAsync);
    public Task ToggleLeftAsync() => SetChannelAsync(TOGGLE_SIID, LEFT_TOGGLE_PIID, TOGGLE_ON_VALUE);

    [Obsolete("Use ToggleRightAsync. Synchronous methods will be removed in 4.0; from synchronous code call ToggleRightAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public void ToggleRight() => RunSync(ToggleRightAsync);
    public Task ToggleRightAsync() => SetChannelAsync(TOGGLE_SIID, RIGHT_TOGGLE_PIID, TOGGLE_ON_VALUE);

    [Obsolete("Use SetModeLeftAsync. Synchronous methods will be removed in 4.0; from synchronous code call SetModeLeftAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public void SetModeLeft(WirelessMode mode) => RunSync(() => SetModeLeftAsync(mode));
    public Task SetModeLeftAsync(WirelessMode mode) =>
        SetChannelAsync(LEFT_SWITCH_SIID, MODE_PIID, (int)mode);

    [Obsolete("Use SetModeRightAsync. Synchronous methods will be removed in 4.0; from synchronous code call SetModeRightAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public void SetModeRight(WirelessMode mode) => RunSync(() => SetModeRightAsync(mode));
    public Task SetModeRightAsync(WirelessMode mode) =>
        SetChannelAsync(RIGHT_SWITCH_SIID, MODE_PIID, (int)mode);

    [Obsolete("Use SetIndicatorLightAsync. Synchronous methods will be removed in 4.0; from synchronous code call SetIndicatorLightAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public void SetIndicatorLight(bool enabled) => RunSync(() => SetIndicatorLightAsync(enabled));
    public Task SetIndicatorLightAsync(bool enabled) =>
        SetChannelAsync(INDICATOR_SIID, INDICATOR_PIID, enabled);

    [Obsolete("Use SetPowerChangeValueAsync. Synchronous methods will be removed in 4.0; from synchronous code call SetPowerChangeValueAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public void SetPowerChangeValue(PowerChangeValue value) => RunSync(() => SetPowerChangeValueAsync(value));
    public Task SetPowerChangeValueAsync(PowerChangeValue value) =>
        SetChannelAsync(POWER_CHANGE_SIID, POWER_CHANGE_PIID, (int)value);

    private Task SetChannelAsync(int siid, int piid, object value)
    {
        try
        {
            if (_mqttTransport is null)
                throw new InvalidOperationException($"Device '{DeviceId}' is not connected to the gateway transport");

            var command = new MeshCommand("set_properties",
                [new MiotWriteProperty(DeviceId, siid, piid, MiioParameters.ToNode(value))]);
            _mqttTransport.Publish("miio/command",
                JsonSerializer.Serialize(command, MiHomeJsonContext.Default.MeshCommand));
            return Task.CompletedTask;
        }
        catch (Exception exception) { return Task.FromException(exception); }
    }

    public override string ToString() =>
        GetBaseInfo(MARKET_MODEL, MODEL) +
        $"Mac: {Mac}, Left: {IsTurnedOnLeft}, Right: {IsTurnedOnRight}, Indicator light: {IsIndicatorLightEnabled}";
}
