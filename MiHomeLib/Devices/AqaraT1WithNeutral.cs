using MiHomeLib.Protocols;
using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiHomeLib.MqttGateway;

namespace MiHomeLib.Devices;

/// <summary>SSM-U01 relay with neutral, supported by Lumi MQTT gateways.</summary>
[ProtocolDeviceModel(DeviceProtocol.LumiMqtt, LUMI_MQTT_MODEL)]
public sealed class AqaraT1WithNeutral : ProtocolMappedDeviceBase, IProtocolMappedManageableDevice, IPowerMeter, ISwitchable
{
    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "SSM-U01";
    /// <summary>Model ID reported by Lumi MQTT gateways.</summary>
    public const string LUMI_MQTT_MODEL = "lumi.switch.n0agl1";
    /// <summary>States reported by the relay.</summary>
    public enum RelayState
    {
        /// <summary>No recognized state has been reported.</summary>
        Unknown = -1,
        /// <summary>The output is on.</summary>
        On = 1,
        /// <summary>The output is off.</summary>
        Off = 0,
    }
    /// <summary>State to apply when power is restored.</summary>
    public enum PowerMemoryState
    {
        /// <summary>Leave the output off when power is restored.</summary>
        PowerOff = 0,
        /// <summary>Restore the preceding output state when power returns.</summary>
        Previous = 1,
    }
    /// <summary>Supported input modes for the external switch.</summary>
    public enum PowerMode
    {
        /// <summary>Momentary input mode.</summary>
        Momentary = 1,
        /// <summary>Toggle input mode.</summary>
        Toggle = 2,
    }
    private static readonly (int siid, int piid) STATE_RES = (2, 1);
    private static readonly (int siid, int piid) LOAD_POWER_RES = (3, 2);
    private static readonly (int siid, int piid) POWER_CONSUMPTION_RES = (3, 1);
    private static readonly (int siid, int piid) POWER_MEMORY_RES = (5, 1);
    private static readonly (int siid, int piid) POWER_MODE_RES = (7, 2);
    private static readonly (int siid, int piid) POWER_OVERLOAD_RES = (5, 6);
    /// <inheritdoc/>
    public override string DeviceId { get; }
    /// <summary>Short identifier supplied when the device is discovered.</summary>
    public int ShortId { get; }

    /// <summary>Creates the device with its identifiers and logger factory.</summary>
    public AqaraT1WithNeutral(string deviceId, int shortId, ILoggerFactory loggerFactory) : base(loggerFactory)
    {
        DeviceId = deviceId;
        ShortId = shortId;
    }

    void IProtocolMappedManageableDevice.SetMqttTransport(IMqttTransport mqttTransport) =>
        AttachMqttTransport(mqttTransport);

    private protected override void ConfigureProtocolMap(ProtocolDeviceMap map)
    {
        map.LumiMqttMiSpec(STATE_RES.siid, STATE_RES.piid, value =>
        {
            var state = value.ReadBoolean() ? RelayState.On : RelayState.Off;
            if (State == state) return;
            SetAndRaise(nameof(OnStateChangeAsync), State, () => State = state, OnStateChangeAsync);
        });
        map.LumiMqttMiSpec(LOAD_POWER_RES.siid, LOAD_POWER_RES.piid,
            value => SetAndRaise(nameof(OnLoadPowerChangeAsync), LoadPower, () => LoadPower = value.ReadSingle(), OnLoadPowerChangeAsync));
        map.LumiMqttMiSpec(POWER_CONSUMPTION_RES.siid, POWER_CONSUMPTION_RES.piid,
            value => SetAndRaise(nameof(OnPowerConsumptionChangeAsync), PowerConsumption, () => PowerConsumption = value.ReadSingle(), OnPowerConsumptionChangeAsync));
    }

    private async Task SendWriteCommandAsync((int siid, int piid) resource, int value, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var transport = RequireZigBee($"Device '{DeviceId}' has not been connected to a gateway, it cannot accept commands.");
        await transport.SendWriteCommandAsync(DeviceId, resource, value, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public float LoadPower { get; private set; }
    /// <summary>Reported energy consumption in kilowatt-hours.</summary>
    public float PowerConsumption { get; private set; }
    /// <summary>Most recently reported relay state.</summary>
    public RelayState State { get; private set; } = RelayState.Unknown;
    bool? ISwitchable.IsOn => State switch
    {
        RelayState.On => true,
        RelayState.Off => false,
        _ => null,
    };

    Task ISwitchable.TurnOnAsync(CancellationToken cancellationToken) => PowerOnAsync(cancellationToken);
    Task ISwitchable.TurnOffAsync(CancellationToken cancellationToken) => PowerOffAsync(cancellationToken);
    Task ISwitchable.ToggleAsync(CancellationToken cancellationToken) => ToggleStateAsync(cancellationToken);
    /// <summary>Raised only when the relay state changes; the previous and the new states are passed in <see cref="ValueChange{T}"/>.</summary>
    public event Func<ValueChange<RelayState>, Task> OnStateChangeAsync = _ => Task.CompletedTask;
    /// <summary>
    /// Raised on every report, including unchanged values. The previous and the new values in watts are passed in <see cref="ValueChange{T}"/>.
    /// </summary>
    public event Func<ValueChange<float>, Task> OnLoadPowerChangeAsync = _ => Task.CompletedTask;
    /// <summary>
    /// Raised on every report, including unchanged values. The previous and the new values in kWh are passed in <see cref="ValueChange{T}"/>.
    /// </summary>
    public event Func<ValueChange<float>, Task> OnPowerConsumptionChangeAsync = _ => Task.CompletedTask;

    /// <summary>Turns the relay on.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public async Task PowerOnAsync(CancellationToken cancellationToken = default)
    {
        await SendWriteCommandAsync(STATE_RES, 1, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Turns the relay off.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public async Task PowerOffAsync(CancellationToken cancellationToken = default)
    {
        await SendWriteCommandAsync(STATE_RES, 0, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Switches the relay to the opposite of its last reported state; does nothing while the state is unknown.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public async Task ToggleStateAsync(CancellationToken cancellationToken = default)
    {
        switch (State)
        {
            case RelayState.Off:
                await SendWriteCommandAsync(STATE_RES, 1, cancellationToken).ConfigureAwait(false);
                break;
            case RelayState.On:
                await SendWriteCommandAsync(STATE_RES, 0, cancellationToken).ConfigureAwait(false);
                break;
        };
    }

    /// <summary>Sets which state the relay restores after a power failure.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public async Task SetPowerMemoryStateAsync(PowerMemoryState state, CancellationToken cancellationToken = default)
    {
        await SendWriteCommandAsync(POWER_MEMORY_RES, (int)state, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Sets the power mode of the relay.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public async Task SetPowerModeAsync(PowerMode mode, CancellationToken cancellationToken = default)
    {
        await SendWriteCommandAsync(POWER_MODE_RES, (int)mode, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Sets the power overload threshold, 0–2200 watts.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public async Task SetPowerOverloadThresholdAsync(int threshold, CancellationToken cancellationToken = default)
    {
        if(threshold < 0 || threshold > 2200)
            throw new ArgumentOutOfRangeException(nameof(threshold), threshold, $"Power overload threshold should be within range 0-2200 watts");

        await SendWriteCommandAsync(POWER_OVERLOAD_RES, threshold, cancellationToken).ConfigureAwait(false);
    }
    /// <inheritdoc/>
    public override string ToString()
    {
        return GetBaseInfo(MARKET_MODEL, LUMI_MQTT_MODEL) +
            $"Load Power: {LoadPower}W, " +
            $"Power Consumption: {PowerConsumption}kWh, Channel State: {State}";
    }
}
