using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiHomeLib.MqttGateway;
using MiHomeLib.Protocols;

namespace MiHomeLib.Devices;

/// <summary>
/// Xiaomi Mesh double wall switch DHKG02ZM (also marked DHKG02CM).
/// </summary>
[ProtocolDeviceModel(DeviceProtocol.LumiMesh, MODEL, PDID)]
public sealed class XiaomiMeshWallSwitchDoubleOpen : ProtocolMappedDeviceBase, IProtocolMappedMeshDevice
{
    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "DHKG02ZM";
    /// <summary>Model ID of the device.</summary>
    public const string MODEL = "zimi.switch.dhkg02";
    /// <summary>Product ID used in gateway discovery.</summary>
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


    /// <inheritdoc/>
    public override string DeviceId { get; }
    /// <summary>MAC address supplied by discovery, or null until known.</summary>
    public string? Mac { get; private set; }

    /// <summary>Left channel state, updated when the gateway reports the property.</summary>
    public bool IsTurnedOnLeft { get; private set; }

    /// <summary>Right channel state, updated when the gateway reports the property.</summary>
    public bool IsTurnedOnRight { get; private set; }

    /// <summary>Raised on every left-channel state report; the previous and the new states are passed in <see cref="ValueChange{T}"/>.</summary>
    public event Func<ValueChange<bool>, Task> OnStateChangeLeftAsync = _ => Task.CompletedTask;

    /// <summary>Raised on every right-channel state report; the previous and the new states are passed in <see cref="ValueChange{T}"/>.</summary>
    public event Func<ValueChange<bool>, Task> OnStateChangeRightAsync = _ => Task.CompletedTask;

    /// <summary>Raised for the device-level click event.</summary>
    public event Func<Task> OnClickAsync = () => Task.CompletedTask;

    /// <summary>Raised when the left physical button is clicked.</summary>
    public event Func<Task> OnLeftClickAsync = () => Task.CompletedTask;

    /// <summary>Raised when the right physical button is clicked.</summary>
    public event Func<Task> OnRightClickAsync = () => Task.CompletedTask;

    /// <summary>Indicator light state, updated when the gateway reports the property.</summary>
    public bool IsIndicatorLightEnabled { get; private set; }

    /// <summary>Raised on every indicator-light report; the previous and the new states are passed in <see cref="ValueChange{T}"/>.</summary>
    public event Func<ValueChange<bool>, Task> OnIndicatorLightChangeAsync = _ => Task.CompletedTask;

    /// <summary>Creates the device with its identifier and logger factory.</summary>
    public XiaomiMeshWallSwitchDoubleOpen(string deviceId, ILoggerFactory loggerFactory) : base(loggerFactory)
    {
        DeviceId = deviceId;
    }

    void IProtocolMappedBleDevice.SetMacAddress(string mac) => Mac = mac;
    void IProtocolMappedManageableDevice.SetMqttTransport(IMqttTransport mqttTransport) => AttachMqttTransport(mqttTransport);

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

    /// <summary>Supported modes for the wired output and wireless switch.</summary>
    public enum WirelessMode
    {
        /// <summary>Wired and wireless mode.</summary>
        WiredAndWireless = 0,
        /// <summary>Wireless-only mode.</summary>
        WirelessOnly = 1,
    }

    /// <summary>Values accepted by the power-change service.</summary>
    public enum PowerChangeValue
    {
        /// <summary>Power-change option labelled 15.</summary>
        Value15 = 0,
        /// <summary>Power-change option labelled 20.</summary>
        Value20 = 1,
        /// <summary>Power-change option labelled 25.</summary>
        Value25 = 2,
    }

    /// <summary>Turns the left channel on.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task TurnOnLeftAsync(CancellationToken cancellationToken = default) => SendMeshPropertyAsync(LEFT_SWITCH_SIID, ON_PIID, true, cancellationToken);

    /// <summary>Turns the left channel off.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task TurnOffLeftAsync(CancellationToken cancellationToken = default) => SendMeshPropertyAsync(LEFT_SWITCH_SIID, ON_PIID, false, cancellationToken);

    /// <summary>Turns the right channel on.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task TurnOnRightAsync(CancellationToken cancellationToken = default) => SendMeshPropertyAsync(RIGHT_SWITCH_SIID, ON_PIID, true, cancellationToken);

    /// <summary>Turns the right channel off.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task TurnOffRightAsync(CancellationToken cancellationToken = default) => SendMeshPropertyAsync(RIGHT_SWITCH_SIID, ON_PIID, false, cancellationToken);

    /// <summary>Toggles the left channel.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task ToggleLeftAsync(CancellationToken cancellationToken = default) => SendMeshPropertyAsync(TOGGLE_SIID, LEFT_TOGGLE_PIID, TOGGLE_ON_VALUE, cancellationToken);

    /// <summary>Toggles the right channel.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task ToggleRightAsync(CancellationToken cancellationToken = default) => SendMeshPropertyAsync(TOGGLE_SIID, RIGHT_TOGGLE_PIID, TOGGLE_ON_VALUE, cancellationToken);

    /// <summary>Sets whether the left channel works in wired and wireless or wireless-only mode.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task SetModeLeftAsync(WirelessMode mode, CancellationToken cancellationToken = default) =>
        SendMeshPropertyAsync(LEFT_SWITCH_SIID, MODE_PIID, (int)mode, cancellationToken);

    /// <summary>Sets whether the right channel works in wired and wireless or wireless-only mode.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task SetModeRightAsync(WirelessMode mode, CancellationToken cancellationToken = default) =>
        SendMeshPropertyAsync(RIGHT_SWITCH_SIID, MODE_PIID, (int)mode, cancellationToken);

    /// <summary>Enables or disables the indicator light.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task SetIndicatorLightAsync(bool enabled, CancellationToken cancellationToken = default) =>
        SendMeshPropertyAsync(INDICATOR_SIID, INDICATOR_PIID, enabled, cancellationToken);

    /// <summary>Sets the value of the power-change service.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task SetPowerChangeValueAsync(PowerChangeValue value, CancellationToken cancellationToken = default) =>
        SendMeshPropertyAsync(POWER_CHANGE_SIID, POWER_CHANGE_PIID, (int)value, cancellationToken);

    /// <inheritdoc/>
    public override string ToString() =>
        GetBaseInfo(MARKET_MODEL, MODEL) +
        $"Mac: {Mac}, Left: {IsTurnedOnLeft}, Right: {IsTurnedOnRight}, Indicator light: {IsIndicatorLightEnabled}";
}
