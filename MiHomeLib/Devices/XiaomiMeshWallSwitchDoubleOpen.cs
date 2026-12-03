using System;
using System.Text.Json;
using System.Threading;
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

    private IMqttTransport? _mqttTransport;

    public override string DeviceId { get; }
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

    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task TurnOnLeftAsync(CancellationToken cancellationToken = default) => SetChannelAsync(LEFT_SWITCH_SIID, ON_PIID, true, cancellationToken);

    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task TurnOffLeftAsync(CancellationToken cancellationToken = default) => SetChannelAsync(LEFT_SWITCH_SIID, ON_PIID, false, cancellationToken);

    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task TurnOnRightAsync(CancellationToken cancellationToken = default) => SetChannelAsync(RIGHT_SWITCH_SIID, ON_PIID, true, cancellationToken);

    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task TurnOffRightAsync(CancellationToken cancellationToken = default) => SetChannelAsync(RIGHT_SWITCH_SIID, ON_PIID, false, cancellationToken);

    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task ToggleLeftAsync(CancellationToken cancellationToken = default) => SetChannelAsync(TOGGLE_SIID, LEFT_TOGGLE_PIID, TOGGLE_ON_VALUE, cancellationToken);

    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task ToggleRightAsync(CancellationToken cancellationToken = default) => SetChannelAsync(TOGGLE_SIID, RIGHT_TOGGLE_PIID, TOGGLE_ON_VALUE, cancellationToken);

    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task SetModeLeftAsync(WirelessMode mode, CancellationToken cancellationToken = default) =>
        SetChannelAsync(LEFT_SWITCH_SIID, MODE_PIID, (int)mode, cancellationToken);

    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task SetModeRightAsync(WirelessMode mode, CancellationToken cancellationToken = default) =>
        SetChannelAsync(RIGHT_SWITCH_SIID, MODE_PIID, (int)mode, cancellationToken);

    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task SetIndicatorLightAsync(bool enabled, CancellationToken cancellationToken = default) =>
        SetChannelAsync(INDICATOR_SIID, INDICATOR_PIID, enabled, cancellationToken);

    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task SetPowerChangeValueAsync(PowerChangeValue value, CancellationToken cancellationToken = default) =>
        SetChannelAsync(POWER_CHANGE_SIID, POWER_CHANGE_PIID, (int)value, cancellationToken);

    private async Task SetChannelAsync(int siid, int piid, object value, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_mqttTransport is null)
            throw new InvalidOperationException($"Device '{DeviceId}' is not connected to the gateway transport");

        var command = new MeshCommand("set_properties",
            [new MiotWriteProperty(DeviceId, siid, piid, MiioParameters.ToNode(value))]);
        await _mqttTransport.PublishAsync("miio/command",
            JsonSerializer.Serialize(command, MiHomeJsonContext.Default.MeshCommand), cancellationToken);
    }

    public override string ToString() =>
        GetBaseInfo(MARKET_MODEL, MODEL) +
        $"Mac: {Mac}, Left: {IsTurnedOnLeft}, Right: {IsTurnedOnRight}, Indicator light: {IsIndicatorLightEnabled}";
}
