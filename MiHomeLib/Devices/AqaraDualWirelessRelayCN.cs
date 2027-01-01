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
    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "LLKZMK11LM";
    /// <summary>Model ID reported by Lumi MQTT gateways.</summary>
    public const string LUMI_MQTT_MODEL = "lumi.relay.c2acn01";
    /// <summary>State reported for a relay channel.</summary>
    public enum ChannelState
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
    /// <summary>Interlock states reported and accepted by the relay.</summary>
    public enum InterlockState
    {
        /// <summary>No recognized state has been reported.</summary>
        Unknown = -1,
        /// <summary>Interlock is enabled.</summary>
        Enabled = 1,
        /// <summary>Interlock is disabled.</summary>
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
    /// <summary>Most recently reported state of the first relay channel.</summary>
    public ChannelState Channel1 { get; private set; } = ChannelState.Unknown;
    /// <summary>Most recently reported state of the second relay channel.</summary>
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
    /// <summary>Most recently reported interlock state.</summary>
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
    /// <inheritdoc/>
    public override string DeviceId { get; }
    /// <summary>Short identifier supplied when the device is discovered.</summary>
    public int ShortId { get; }
    /// <inheritdoc/>
    public byte LinkQuality { get; private set; }
    /// <summary>Most recently reported chip temperature.</summary>
    public byte ChipTemperature { get; private set; }

    /// <summary>Raised on every report; the previous and the new values are passed in <see cref="ValueChange{T}"/>.</summary>
    public event Func<ValueChange<byte>, Task> OnLinkQualityChangeAsync = _ => Task.CompletedTask;
    /// <summary>Raised on every report; the previous and the new values are passed in <see cref="ValueChange{T}"/>.</summary>
    public event Func<ValueChange<byte>, Task> OnChipTemperatureChangeAsync = _ => Task.CompletedTask;

    /// <summary>Creates the device with its identifiers and logger factory.</summary>
    public AqaraDualWirelessRelayCN(string deviceId, int shortId, ILoggerFactory loggerFactory) : base(loggerFactory)
    {
        DeviceId = deviceId;
        ShortId = shortId;
    }

    void IProtocolMappedManageableDevice.SetMqttTransport(IMqttTransport mqttTransport) =>
        AttachMqttTransport(mqttTransport);

    private protected override void ConfigureProtocolMap(ProtocolDeviceMap map)
    {
        map.LumiMqtt(CHANNEL1_RES_NAME, "channel_0",
            value => UpdateChannel1(ToChannelState(value.ReadInt32())),
            value => Channel1 = StringToState(value.GetValue<string>()),
            value =>
            {
                var state = StringToState(value.GetValue<string>());
                if (state != ChannelState.Unknown) UpdateChannel1(state);
            });
        map.LumiMqtt(CHANNEL2_RES_NAME, "channel_1",
            value => UpdateChannel2(ToChannelState(value.ReadInt32())),
            value => Channel2 = StringToState(value.GetValue<string>()),
            value =>
            {
                var state = StringToState(value.GetValue<string>());
                if (state != ChannelState.Unknown) UpdateChannel2(state);
            });
        map.LumiMqtt(VOLTAGE_RES_NAME, "load_voltage",
            value => UpdateVoltage(value.ReadInt32() / 1000f),
            value => Voltage = value.GetValue<int>() / 1000f,
            value => UpdateIfChanged(Voltage, value.GetValue<int>() / 1000f, UpdateVoltage));
        map.LumiMqtt(LOAD_POWER_RES_NAME, "load_power",
            value => UpdateLoadPower(value.ReadSingle()),
            value => LoadPower = value.ReadSingle(),
            value => UpdateIfChanged(LoadPower, value.ReadSingle(), UpdateLoadPower));
        map.LumiMqtt(INTERLOCK_RES_NAME, "enable_motor_mode",
            value => Interlock = ToInterlockState(value.ReadInt32()),
            value => Interlock = ToInterlockState(value.GetValue<int>()));
        map.LumiMqtt("8.0.2007", "lqi",
            value => UpdateLinkQuality(value.ReadByte()),
            value => LinkQuality = checked((byte)value.GetValue<int>()),
            value => UpdateIfChanged(LinkQuality, checked((byte)value.GetValue<int>()), UpdateLinkQuality));
        map.LumiMqtt("8.0.2006", "chip_temperature",
            value => UpdateChipTemperature(value.ReadByte()),
            value => ChipTemperature = checked((byte)value.GetValue<int>()),
            value => UpdateIfChanged(ChipTemperature, checked((byte)value.GetValue<int>()), UpdateChipTemperature));
        map.LumiMqtt(ENERGY_RES_NAME, value => SetAndRaise(nameof(OnEnergyChangeAsync), Energy, () => Energy = value.ReadSingle(), OnEnergyChangeAsync));
        map.LumiMqtt(LOAD_CURRENT_RES_NAME, value => SetAndRaise(nameof(OnCurrentChangeAsync), Current, () => Current = value.ReadSingle(), OnCurrentChangeAsync));
        // Acknowledgement of a setting that is not exposed as a reported property.
        map.LumiMqtt(POWER_MEMORY_RES_NAME, _ => { });
    }

    private void UpdateVoltage(float value) =>
        SetAndRaise(nameof(OnVoltageChangeAsync), Voltage, () => Voltage = value, OnVoltageChangeAsync);

    private void UpdateLoadPower(float value) =>
        SetAndRaise(nameof(OnLoadPowerChangeAsync), LoadPower, () => LoadPower = value, OnLoadPowerChangeAsync);

    private void UpdateLinkQuality(byte value) =>
        SetAndRaise(nameof(OnLinkQualityChangeAsync), LinkQuality, () => LinkQuality = value, OnLinkQualityChangeAsync);

    private void UpdateChipTemperature(byte value) =>
        SetAndRaise(nameof(OnChipTemperatureChangeAsync), ChipTemperature, () => ChipTemperature = value, OnChipTemperatureChangeAsync);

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







    private async Task SendWriteCommandAsync(string resource, int value, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var transport = RequireZigBee($"Device '{DeviceId}' has not been connected to a gateway, it cannot accept commands.");
        await transport.SendWriteCommandAsync(DeviceId, resource, value, cancellationToken).ConfigureAwait(false);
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
    /// <inheritdoc/>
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
        var transport = RequireZigBee($"Device '{DeviceId}' has not been connected to a gateway, it cannot accept commands.");
        return transport.SendConfirmedWriteCommandAsync(DeviceId, resource, (int)state, cancellationToken);
    }


    /// <summary>Turns channel 1 on.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public async Task Channel1PowerOnAsync(CancellationToken cancellationToken = default)
    {
        await SendWriteCommandAsync(CHANNEL1_RES_NAME, 1, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Turns channel 1 off.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public async Task Channel1PowerOffAsync(CancellationToken cancellationToken = default)
    {
        await SendWriteCommandAsync(CHANNEL1_RES_NAME, 0, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Switches channel 1 to the opposite of its last reported state.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.
    /// When the state is unknown the channel is switched on.</remarks>
    public async Task Channel1ToggleStateAsync(CancellationToken cancellationToken = default)
    {
        await SendWriteCommandAsync(CHANNEL1_RES_NAME, Channel1 == ChannelState.On ? 0 : 1, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Turns channel 2 on.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public async Task Channel2PowerOnAsync(CancellationToken cancellationToken = default)
    {
        await SendWriteCommandAsync(CHANNEL2_RES_NAME, 1, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Turns channel 2 off.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public async Task Channel2PowerOffAsync(CancellationToken cancellationToken = default)
    {
        await SendWriteCommandAsync(CHANNEL2_RES_NAME, 0, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Switches channel 2 to the opposite of its last reported state.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.
    /// When the state is unknown the channel is switched on.</remarks>
    public async Task Channel2ToggleStateAsync(CancellationToken cancellationToken = default)
    {
        await SendWriteCommandAsync(CHANNEL2_RES_NAME, Channel2 == ChannelState.On ? 0 : 1, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Sets which state the relay restores after a power failure.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public async Task SetPowerMemoryStateAsync(PowerMemoryState state, CancellationToken cancellationToken = default)
    {
        await SendWriteCommandAsync(POWER_MEMORY_RES_NAME, (int)state, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Sets whether the two channels are interlocked.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public async Task SetInterlockAsync(InterlockState state, CancellationToken cancellationToken = default)
    {
        await SendWriteCommandAsync(INTERLOCK_RES_NAME, (int)state, cancellationToken).ConfigureAwait(false);
    }
}
