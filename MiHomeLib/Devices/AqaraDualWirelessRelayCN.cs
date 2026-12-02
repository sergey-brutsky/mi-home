using MiHomeLib.Protocols;
using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiHomeLib.MqttGateway;

namespace MiHomeLib.Devices;

/// <summary>LLKZMK11LM dual relay, supported by Lumi MQTT gateways.</summary>
[ProtocolDeviceModel(DeviceProtocol.LumiMqtt, LUMI_MQTT_MODEL)]
public sealed class AqaraDualWirelessRelayCN : ProtocolMappedDeviceBase, IProtocolMappedManageableDevice, ILinkQualityReporter, IPowerMeter
{
    public const string MARKET_MODEL = "LLKZMK11LM";
    public const string LUMI_MQTT_MODEL = "lumi.relay.c2acn01";
    public enum ChannelState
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
    public enum InterlockState
    {
        Unknown = -1,
        Enabled = 1,
        Disabled = 0,
    }
    private const string CHANNEL1_RES_NAME = "4.1.85";
    private const string CHANNEL2_RES_NAME = "4.2.85";
    private const string VOLTAGE_RES_NAME = "0.11.85";
    private const string LOAD_POWER_RES_NAME = "0.12.85";
    private const string ENERGY_RES_NAME = "0.13.85";
    private const string LOAD_CURRENT_RES_NAME = "0.14.85";
    private const string POWER_MEMORY_RES_NAME = "8.0.2030";
    private const string INTERLOCK_RES_NAME = "4.9.85";
    public ChannelState Channel1 { get; private set; } = ChannelState.Unknown;
    public ChannelState Channel2 { get; private set; } = ChannelState.Unknown;
    /// <summary>
    /// Voltage in volts
    /// </summary>
    public float Voltage { get; private set; }
    /// <summary>
    /// Load power in watt
    /// </summary>
    public float LoadPower { get; private set; }
    /// <summary>
    /// Consumed energy as reported by the gateway
    /// </summary>
    public float Energy { get; private set; }
    /// <summary>
    /// Load current in milliamperes
    /// </summary>
    public float Current { get; private set; }
    public InterlockState Interlock { get; private set; } = InterlockState.Unknown;
    /// <summary>Raised only when the channel state changes; the previous and the new states are passed in <see cref="ValueChange{T}"/>.</summary>
    public event Func<ValueChange<ChannelState>, Task> OnChannel1StateChangeAsync = _ => Task.CompletedTask;
    /// <summary>Raised only when the channel state changes; the previous and the new states are passed in <see cref="ValueChange{T}"/>.</summary>
    public event Func<ValueChange<ChannelState>, Task> OnChannel2StateChangeAsync = _ => Task.CompletedTask;
    /// <summary>Raised on every report, including unchanged values; the previous and the new values are passed in <see cref="ValueChange{T}"/>.</summary>
    public event Func<ValueChange<float>, Task> OnLoadPowerChangeAsync = _ => Task.CompletedTask;
    /// <summary>Raised on every report, including unchanged values; the previous and the new values are passed in <see cref="ValueChange{T}"/>.</summary>
    public event Func<ValueChange<float>, Task> OnVoltageChangeAsync = _ => Task.CompletedTask;
    /// <summary>Raised on every report, including unchanged values; the previous and the new values are passed in <see cref="ValueChange{T}"/>.</summary>
    public event Func<ValueChange<float>, Task> OnEnergyChangeAsync = _ => Task.CompletedTask;
    /// <summary>Raised on every report, including unchanged values; the previous and the new values are passed in <see cref="ValueChange{T}"/>.</summary>
    public event Func<ValueChange<float>, Task> OnCurrentChangeAsync = _ => Task.CompletedTask;
    private ZigBeeTransport? _zigBeeTransport;
    public override string DeviceId { get; }
    public int ShortId { get; }
    public byte LinkQuality { get; private set; }
    public byte ChipTemperature { get; private set; }

    /// <summary>Raised on every report; the previous and the new values are passed in <see cref="ValueChange{T}"/>.</summary>
    public event Func<ValueChange<byte>, Task> OnLinkQualityChangeAsync = _ => Task.CompletedTask;
    /// <summary>Raised on every report; the previous and the new values are passed in <see cref="ValueChange{T}"/>.</summary>
    public event Func<ValueChange<byte>, Task> OnChipTemperatureChangeAsync = _ => Task.CompletedTask;

    public AqaraDualWirelessRelayCN(string deviceId, int shortId, ILoggerFactory loggerFactory) : base(loggerFactory)
    {
        DeviceId = deviceId;
        ShortId = shortId;
    }

    void IProtocolMappedManageableDevice.SetMqttTransport(IMqttTransport mqttTransport) =>
        _zigBeeTransport = new ZigBeeTransport(mqttTransport);

    private protected override void ConfigureProtocolMap(ProtocolDeviceMap map)
    {
        map.LumiMqtt(CHANNEL1_RES_NAME, "channel_0",
            value => UpdateChannel1(ToChannelState(value.ReadInt32())),
            value => Channel1 = StringToState(value.GetValue<string>()));
        map.LumiMqtt(CHANNEL2_RES_NAME, "channel_1",
            value => UpdateChannel2(ToChannelState(value.ReadInt32())),
            value => Channel2 = StringToState(value.GetValue<string>()));
        map.LumiMqtt(VOLTAGE_RES_NAME, "load_voltage",
            value => SetAndRaise(nameof(OnVoltageChangeAsync), Voltage, () => Voltage = value.ReadInt32() / 1000f, OnVoltageChangeAsync),
            value => Voltage = value.GetValue<int>() / 1000f);
        map.LumiMqtt(LOAD_POWER_RES_NAME, "load_power",
            value => SetAndRaise(nameof(OnLoadPowerChangeAsync), LoadPower, () => LoadPower = value.ReadSingle(), OnLoadPowerChangeAsync),
            value => LoadPower = value.ReadSingle());
        map.LumiMqtt(INTERLOCK_RES_NAME, "enable_motor_mode",
            value => Interlock = ToInterlockState(value.ReadInt32()),
            value => Interlock = ToInterlockState(value.GetValue<int>()));
        map.LumiMqtt("8.0.2007", "lqi",
            value => SetAndRaise(nameof(OnLinkQualityChangeAsync), LinkQuality, () => LinkQuality = value.ReadByte(), OnLinkQualityChangeAsync),
            value => LinkQuality = checked((byte)value.GetValue<int>()));
        map.LumiMqtt("8.0.2006", "chip_temperature",
            value => SetAndRaise(nameof(OnChipTemperatureChangeAsync), ChipTemperature, () => ChipTemperature = value.ReadByte(), OnChipTemperatureChangeAsync),
            value => ChipTemperature = checked((byte)value.GetValue<int>()));
        map.LumiMqtt(ENERGY_RES_NAME, value => SetAndRaise(nameof(OnEnergyChangeAsync), Energy, () => Energy = value.ReadSingle(), OnEnergyChangeAsync));
        map.LumiMqtt(LOAD_CURRENT_RES_NAME, value => SetAndRaise(nameof(OnCurrentChangeAsync), Current, () => Current = value.ReadSingle(), OnCurrentChangeAsync));
        // Acknowledgement of a setting that is not exposed as a reported property.
        map.LumiMqtt(POWER_MEMORY_RES_NAME, _ => { });
    }

    private static ChannelState ToChannelState(int value) =>
        value == 1 ? ChannelState.On : value == 0 ? ChannelState.Off : ChannelState.Unknown;

    private static InterlockState ToInterlockState(int value) =>
        value == 1 ? InterlockState.Enabled : value == 0 ? InterlockState.Disabled : InterlockState.Unknown;

    private void UpdateChannel1(ChannelState value)
    {
        if (Channel1 == value) return;
        SetAndRaise(nameof(OnChannel1StateChangeAsync), Channel1, () => Channel1 = value, OnChannel1StateChangeAsync);
    }

    private void UpdateChannel2(ChannelState value)
    {
        if (Channel2 == value) return;
        SetAndRaise(nameof(OnChannel2StateChangeAsync), Channel2, () => Channel2 = value, OnChannel2StateChangeAsync);
    }







    private void SendWriteCommand(string resource, int value, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_zigBeeTransport is null)
            throw new NotSupportedException($"Device '{DeviceId}' has not been connected to a gateway, it cannot accept commands.");
        _zigBeeTransport.SendWriteCommand(DeviceId, resource, value);
    }

    private ChannelState StringToState(string state)
    {
        return state switch
        {
            "on" => ChannelState.On,
            "off" => ChannelState.Off,
            _ => ChannelState.Unknown
        };
    }
    public override string ToString()
    {
        return GetBaseInfo(MARKET_MODEL, LUMI_MQTT_MODEL) +
            $"Channel 1: {Channel1}, " +
            $"Channel 2: {Channel2}, " +
            $"Voltage: {Voltage}V, " +
            $"Load Power: {LoadPower}W, " +
            $"Interlock state: {Interlock}, " +
            $"ChipTemperature: {ChipTemperature}°C, LinkQuality: {LinkQuality}";
    }
    /// <summary>Sets channel 1 through Lumi MQTT and waits for a matching device write_ack. A timeout means the outcome is unknown.</summary>
    public Task SetChannel1StateConfirmedAsync(ChannelState state, CancellationToken cancellationToken = default) => SetChannelStateConfirmedAsync(CHANNEL1_RES_NAME, state, cancellationToken);


    /// <summary>Sets channel 2 through Lumi MQTT and waits for a matching device write_ack. A timeout means the outcome is unknown.</summary>
    public Task SetChannel2StateConfirmedAsync(ChannelState state, CancellationToken cancellationToken = default) => SetChannelStateConfirmedAsync(CHANNEL2_RES_NAME, state, cancellationToken);


    private Task SetChannelStateConfirmedAsync(string resource, ChannelState state, CancellationToken cancellationToken)
    {
        if (state is not (ChannelState.On or ChannelState.Off))
            throw new ArgumentOutOfRangeException(nameof(state));
        if (_zigBeeTransport is null)
            throw new NotSupportedException($"Device '{DeviceId}' has not been connected to a gateway, it cannot accept commands.");
        return _zigBeeTransport.SendConfirmedWriteCommandAsync(DeviceId, resource, (int)state, cancellationToken);
    }


    /// <inheritdoc cref="Channel1PowerOnAsync"/>
    /// <remarks>The token is checked before the command is sent.</remarks>
    public Task Channel1PowerOnAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            SendWriteCommand(CHANNEL1_RES_NAME, 1, cancellationToken);
            return Task.CompletedTask;
        }
        catch (Exception exception) { return Task.FromException(exception); }
    }

    /// <inheritdoc cref="Channel1PowerOffAsync"/>
    /// <remarks>The token is checked before the command is sent.</remarks>
    public Task Channel1PowerOffAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            SendWriteCommand(CHANNEL1_RES_NAME, 0, cancellationToken);
            return Task.CompletedTask;
        }
        catch (Exception exception) { return Task.FromException(exception); }
    }

    /// <inheritdoc cref="Channel1ToggleStateAsync"/>
    /// <remarks>The token is checked before the command is sent.</remarks>
    public Task Channel1ToggleStateAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            switch (Channel1)
            {
                case ChannelState.Off:
                    SendWriteCommand(CHANNEL1_RES_NAME, 1, cancellationToken);
                    break;
                case ChannelState.On:
                    SendWriteCommand(CHANNEL1_RES_NAME, 0, cancellationToken);
                    break;
            };
            return Task.CompletedTask;
        }
        catch (Exception exception) { return Task.FromException(exception); }
    }

    /// <inheritdoc cref="Channel2PowerOnAsync"/>
    /// <remarks>The token is checked before the command is sent.</remarks>
    public Task Channel2PowerOnAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            SendWriteCommand(CHANNEL2_RES_NAME, 1, cancellationToken);
            return Task.CompletedTask;
        }
        catch (Exception exception) { return Task.FromException(exception); }
    }

    /// <inheritdoc cref="Channel2PowerOffAsync"/>
    /// <remarks>The token is checked before the command is sent.</remarks>
    public Task Channel2PowerOffAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            SendWriteCommand(CHANNEL2_RES_NAME, 0, cancellationToken);
            return Task.CompletedTask;
        }
        catch (Exception exception) { return Task.FromException(exception); }
    }

    /// <inheritdoc cref="Channel2ToggleStateAsync"/>
    /// <remarks>The token is checked before the command is sent.</remarks>
    public Task Channel2ToggleStateAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            switch (Channel2)
            {
                case ChannelState.Off:
                    SendWriteCommand(CHANNEL2_RES_NAME, 1, cancellationToken);
                    break;
                case ChannelState.On:
                    SendWriteCommand(CHANNEL2_RES_NAME, 0, cancellationToken);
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
            SendWriteCommand(POWER_MEMORY_RES_NAME, (int)state, cancellationToken);
            return Task.CompletedTask;
        }
        catch (Exception exception) { return Task.FromException(exception); }
    }

    /// <inheritdoc cref="SetInterlockAsync"/>
    /// <remarks>The token is checked before the command is sent.</remarks>
    public Task SetInterlockAsync(InterlockState state, CancellationToken cancellationToken = default)
    {
        try
        {
            SendWriteCommand(INTERLOCK_RES_NAME, (int)state, cancellationToken);
            return Task.CompletedTask;
        }
        catch (Exception exception) { return Task.FromException(exception); }
    }
}
