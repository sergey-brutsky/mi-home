// Support for this device has been implemented on top of https://home.miot-spec.com/spec?type=urn%3Amiot-spec-v2%3Adevice%3Aswitch%3A0000A003%3Azimi-dhkg01%3A2%3A0000C808

using MiHomeLib.Protocols;
using MiHomeLib.MqttGateway;
using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace MiHomeLib.Devices;

/// <summary>
/// Xiaomi Smart Wall Switch Single Open DHKG01CM, Bluetooth Mesh
/// </summary>
[ProtocolDeviceModel(DeviceProtocol.LumiMesh, MODEL, PDID)]
public sealed class XiaomiMeshWallSwitchSingleOpen : ProtocolMappedDeviceBase, IProtocolMappedMeshDevice, ISwitchable
{
    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "DHKG01CM";
    /// <summary>Model ID of the device.</summary>
    public const string MODEL = "zimi.switch.dhkg01";
    /// <summary>Product ID used in gateway discovery.</summary>
    public const int PDID = 1945;

    private const int SWITCH_SIID = 2;
    private const int ON_PIID = 1;
    private const int MODE_PIID = 2;
    private const int TOGGLE_SIID = 5;
    private const int TOGGLE_PIID = 1;
    private const int TOGGLE_ON_VALUE = 1;
    private const int INDICATOR_SIID = 10;
    private const int INDICATOR_PIID = 1;
    private const int POWER_CHANGE_SIID = 7;
    private const int POWER_CHANGE_PIID = 1;
    private const int CLICK_SIID = 8;
    private const int CLICK_EIID = 1;

    /// <inheritdoc/>
    public override string DeviceId { get; }
    /// <summary>MAC address supplied by discovery, or null until known.</summary>
    public string? Mac { get; private set; }
    bool? ISwitchable.IsOn => HasKnownState ? IsTurnedOn : null;

    Task ISwitchable.TurnOnAsync(CancellationToken cancellationToken) => TurnOnAsync(cancellationToken);
    Task ISwitchable.TurnOffAsync(CancellationToken cancellationToken) => TurnOffAsync(cancellationToken);
    Task ISwitchable.ToggleAsync(CancellationToken cancellationToken) => ToggleAsync(cancellationToken);

    /// <summary>Creates the device with its identifier and logger factory.</summary>
    public XiaomiMeshWallSwitchSingleOpen(string deviceId, ILoggerFactory loggerFactory) : base(loggerFactory)
    {
        DeviceId = deviceId;
    }

    void IProtocolMappedBleDevice.SetMacAddress(string mac) => Mac = mac;
    void IProtocolMappedManageableDevice.SetMqttTransport(IMqttTransport mqttTransport) => AttachMqttTransport(mqttTransport);

    private protected override void ConfigureProtocolMap(ProtocolDeviceMap map)
    {
        map.LumiMeshMiSpec(SWITCH_SIID, ON_PIID, value => SetAndRaise(nameof(OnStateChangeAsync), IsTurnedOn, () =>
        {
            IsTurnedOn = value.ReadBoolean();
            HasKnownState = true;
            return IsTurnedOn;
        }, OnStateChangeAsync));
        map.LumiMeshMiSpec(INDICATOR_SIID, INDICATOR_PIID,
            value => SetAndRaise(nameof(OnIndicatorLightChangeAsync), IsIndicatorLightEnabled, () => IsIndicatorLightEnabled = value.ReadBoolean(), OnIndicatorLightChangeAsync));
        map.LumiMeshMiSpecEvent(CLICK_SIID, CLICK_EIID, _ => RaiseEvent(nameof(OnClickAsync), OnClickAsync));
    }

    /// <summary>Supported modes for the wired output and wireless switch.</summary>
    public enum WirelessMode
    {
        /// <summary>Wired and wireless mode.</summary>
        WiredAndWireless = 0,
        /// <summary>Wireless-only mode.</summary>
        WirelessOnly = 1,
    }

    /// <summary>
    /// Values of the power-change service. The spec labels the property "scan window value" and gives no units
    /// </summary>
    public enum PowerChangeValue
    {
        /// <summary>Power-change option labelled 15.</summary>
        Value15 = 0,
        /// <summary>Power-change option labelled 20.</summary>
        Value20 = 1,
        /// <summary>Power-change option labelled 25.</summary>
        Value25 = 2,
    }

    /// <summary>
    /// Current state of the switch, updated from properties_changed reports
    /// </summary>
    public bool IsTurnedOn { get; private set; }

    /// <summary>True after the first state report; until then <see cref="IsTurnedOn"/> is false by default.</summary>
    public bool HasKnownState { get; private set; }

    /// <summary>
    /// Raised on every state report, including unchanged values; the previous and the new states are passed in <see cref="ValueChange{T}"/>.
    /// </summary>
    public event Func<ValueChange<bool>, Task> OnStateChangeAsync = (_) => Task.CompletedTask;

    /// <summary>
    /// Physical click on the switch button
    /// </summary>
    public event Func<Task> OnClickAsync = () => Task.CompletedTask;

    /// <summary>
    /// Indicator light state, updated from properties_changed reports. False until the device reports it
    /// </summary>
    public bool IsIndicatorLightEnabled { get; private set; }

    /// <summary>
    /// Raised on every indicator report, including unchanged values; the previous and the new states are passed in <see cref="ValueChange{T}"/>.
    /// </summary>
    public event Func<ValueChange<bool>, Task> OnIndicatorLightChangeAsync = (_) => Task.CompletedTask;


    /// <summary>Turns the switch on.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public async Task TurnOnAsync(CancellationToken cancellationToken = default)
    {
        await SendMeshPropertyAsync(SWITCH_SIID, ON_PIID, true, cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Turns the switch off.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public async Task TurnOffAsync(CancellationToken cancellationToken = default)
    {
        await SendMeshPropertyAsync(SWITCH_SIID, ON_PIID, false, cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Toggles the switch.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public async Task ToggleAsync(CancellationToken cancellationToken = default)
    {
        await SendMeshPropertyAsync(TOGGLE_SIID, TOGGLE_PIID, TOGGLE_ON_VALUE, cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Sets whether the switch works in wired and wireless or wireless-only mode.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public async Task SetModeAsync(WirelessMode mode, CancellationToken cancellationToken = default)
    {
        await SendMeshPropertyAsync(SWITCH_SIID, MODE_PIID, (int)mode, cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Enables or disables the indicator light.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public async Task SetIndicatorLightAsync(bool enabled, CancellationToken cancellationToken = default)
    {
        await SendMeshPropertyAsync(INDICATOR_SIID, INDICATOR_PIID, enabled, cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Sets the value of the power-change service.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public async Task SetPowerChangeValueAsync(PowerChangeValue value, CancellationToken cancellationToken = default)
    {
        await SendMeshPropertyAsync(POWER_CHANGE_SIID, POWER_CHANGE_PIID, (int)value, cancellationToken).ConfigureAwait(false);
    }



    /// <inheritdoc/>
    public override string ToString() => GetBaseInfo(MARKET_MODEL, MODEL) + $"Mac: {Mac}, On: {IsTurnedOn}, Indicator light: {IsIndicatorLightEnabled}";
}
