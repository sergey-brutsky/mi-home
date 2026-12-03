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
    public const string MARKET_MODEL = "SSM-U01";
    public const string LUMI_MQTT_MODEL = "lumi.switch.n0agl1";
    public enum RelayState
    {
        Unknown = -1,
        On = 1,
        Off = 0,
    }
    public enum PowerMemoryState
    {
        PowerOff = 0,
        Previous = 1,
    }
    public enum PowerMode
    {
        Momentary = 1,
        Toggle = 2,
    }
    private static readonly (int siid, int piid) STATE_RES = (2, 1);
    private static readonly (int siid, int piid) LOAD_POWER_RES = (3, 2);
    private static readonly (int siid, int piid) POWER_CONSUMPTION_RES = (3, 1);
    private static readonly (int siid, int piid) POWER_MEMORY_RES = (5, 1);
    private static readonly (int siid, int piid) POWER_MODE_RES = (7, 2);
    private static readonly (int siid, int piid) POWER_OVERLOAD_RES = (5, 6);
    private ZigBeeTransport? _zigBeeTransport;
    public override string DeviceId { get; }
    public int ShortId { get; }

    public AqaraT1WithNeutral(string deviceId, int shortId, ILoggerFactory loggerFactory) : base(loggerFactory)
    {
        DeviceId = deviceId;
        ShortId = shortId;
    }

    void IProtocolMappedManageableDevice.SetMqttTransport(IMqttTransport mqttTransport) =>
        _zigBeeTransport = new ZigBeeTransport(mqttTransport);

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

    private void SendWriteCommand((int siid, int piid) resource, int value, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_zigBeeTransport is null)
            throw new NotSupportedException($"Device '{DeviceId}' has not been connected to a gateway, it cannot accept commands.");
        _zigBeeTransport.SendWriteCommand(DeviceId, resource, value);
    }

    public float LoadPower { get; private set; }
    public float PowerConsumption { get; private set; }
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

    /// <inheritdoc cref="PowerOnAsync"/>
    /// <remarks>The token is checked before the command is sent.</remarks>
    public Task PowerOnAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            SendWriteCommand(STATE_RES, 1, cancellationToken);
            return Task.CompletedTask;
        }
        catch (Exception exception) { return Task.FromException(exception); }
    }

    /// <inheritdoc cref="PowerOffAsync"/>
    /// <remarks>The token is checked before the command is sent.</remarks>
    public Task PowerOffAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            SendWriteCommand(STATE_RES, 0, cancellationToken);
            return Task.CompletedTask;
        }
        catch (Exception exception) { return Task.FromException(exception); }
    }

    /// <inheritdoc cref="ToggleStateAsync"/>
    /// <remarks>The token is checked before the command is sent.</remarks>
    public Task ToggleStateAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            switch (State)
            {
                case RelayState.Off:
                    SendWriteCommand(STATE_RES, 1, cancellationToken);
                    break;
                case RelayState.On:
                    SendWriteCommand(STATE_RES, 0, cancellationToken);
                    break;
            };
            return Task.CompletedTask;
        }
        catch (Exception exception) { return Task.FromException(exception); }
    }

    /// <inheritdoc cref="SetPowerMemoryStateAsync"/>
    /// <remarks>The token is checked before the command is sent.</remarks>
    public Task SetPowerMemoryStateAsync(PowerMemoryState state, CancellationToken cancellationToken = default)
    {
        try
        {
            SendWriteCommand(POWER_MEMORY_RES, (int)state, cancellationToken);
            return Task.CompletedTask;
        }
        catch (Exception exception) { return Task.FromException(exception); }
    }

    /// <inheritdoc cref="SetPowerModeAsync"/>
    /// <remarks>The token is checked before the command is sent.</remarks>
    public Task SetPowerModeAsync(PowerMode mode, CancellationToken cancellationToken = default)
    {
        try
        {
            SendWriteCommand(POWER_MODE_RES, (int)mode, cancellationToken);
            return Task.CompletedTask;
        }
        catch (Exception exception) { return Task.FromException(exception); }
    }

    /// <inheritdoc cref="SetPowerOverloadThresholdAsync"/>
    /// <remarks>The token is checked before the command is sent.</remarks>
    public Task SetPowerOverloadThresholdAsync(int threshold, CancellationToken cancellationToken = default)
    {
        try
        {
            if(threshold < 0 || threshold > 2200)
                throw new ArgumentOutOfRangeException(nameof(threshold), threshold, $"Power overload threshold should be within range 0-2200 watts");

            SendWriteCommand(POWER_OVERLOAD_RES, threshold, cancellationToken);
            return Task.CompletedTask;
        }
        catch (Exception exception) { return Task.FromException(exception); }
    }
    public override string ToString()
    {
        return GetBaseInfo(MARKET_MODEL, LUMI_MQTT_MODEL) +
            $"Load Power: {LoadPower}W, " +
            $"Power Consumption: {PowerConsumption}kWh, Channel State: {State}";
    }
}
