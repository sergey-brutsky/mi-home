using MiHomeLib.Protocols;
using MiHomeLib.XiaomiGateway2;
using System;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiHomeLib.MqttGateway;

namespace MiHomeLib.Devices;

/// <summary>ZNCZ02LM smart plug shared by Xiaomi Gateway 2 and Lumi MQTT gateways.</summary>
[ProtocolDeviceModel(DeviceProtocol.XiaomiGateway2, XIAOMI_GATEWAY2_MODEL)]
[ProtocolDeviceModel(DeviceProtocol.LumiMqtt, LUMI_MQTT_MODEL)]
public sealed class XiaomiMiSmartPowerPlugCN : ProtocolMappedDeviceBase, IProtocolMappedManageableDevice, IProtocolMappedGateway2ManageableDevice, ILinkQualityReporter, IPowerMeter, ISwitchable
{
    public const string MARKET_MODEL = "ZNCZ02LM";
    public const string XIAOMI_GATEWAY2_MODEL = "plug";
    public const string LUMI_MQTT_MODEL = "lumi.plug";

    public enum PlugState
    {
        Off = 0,
        On = 1,
    }

    public enum PowerMemoryState
    {
        PowerOff = 0,
        Previous = 1,
    }

    public enum ChargeProtect
    {
        Off = 0,
        On = 1, // when load is less then 2w for half an hour, plug will turn off automatically
    }

    public enum LedState
    {
        TurnOffAtNightTime = 0, // from mihome app night time is from 21:00 till 09:00
        AlwaysOn = 1,
    }

    private const string STATE_RES_NAME = "4.1.85";
    private const string POWER_ON_STATE_RES_NAME = "8.0.2030";
    private const string CHARGE_PROTECTION_RES_NAME = "8.0.2031";
    private const string LED_STATE_RES_NAME = "8.0.2032";

    private ZigBeeTransport? _zigBeeTransport;
    private IGateway2Writer? _gateway2;
    private const PlugState UnknownState = (PlugState)(-1);
    private volatile PlugState _state = UnknownState;

    public override string DeviceId { get; }
    public int ShortId { get; }
    public PlugState State => _state == PlugState.On ? PlugState.On : PlugState.Off;
    bool? ISwitchable.IsOn => HasKnownState ? State == PlugState.On : null;

    Task ISwitchable.TurnOnAsync(CancellationToken cancellationToken) => PowerOnAsync(cancellationToken);
    Task ISwitchable.TurnOffAsync(CancellationToken cancellationToken) => PowerOffAsync(cancellationToken);
    Task ISwitchable.ToggleAsync(CancellationToken cancellationToken) => ToggleStateAsync(cancellationToken);

    /// <summary>True after the gateway returns or reports a valid on/off state.</summary>
    public bool HasKnownState => _state != UnknownState;

    /// <summary>
    /// Load power in watts
    /// </summary>
    public float LoadPower { get; private set; }

    /// <summary>
    /// Read by Lumi MQTT gateways at discovery, always 0 on Xiaomi Gateway 2
    /// </summary>
    public int MaxPower { get; private set; }

    /// <summary>
    /// Consumed energy as Xiaomi Gateway 2 reports it, always 0 on Lumi MQTT gateways
    /// </summary>
    public int PowerConsumed { get; private set; }

    /// <summary>
    /// 1 when a load is connected, as Xiaomi Gateway 2 reports it, always 0 on Lumi MQTT gateways
    /// </summary>
    public int Inuse { get; private set; }

    /// <summary>
    /// Reported by Xiaomi Gateway 2 only, always 0 on Lumi MQTT gateways
    /// </summary>
    public float Voltage { get; private set; }

    /// <summary>
    /// Reported by Lumi MQTT gateways only, always 0 on Xiaomi Gateway 2
    /// </summary>
    public byte LinkQuality { get; private set; }

    /// <summary>
    /// Reported by Lumi MQTT gateways only, always 0 on Xiaomi Gateway 2
    /// </summary>
    public byte ChipTemperature { get; private set; }

    /// <summary>
    /// Raised when the plug is turned on or off, only when the state really changes; the previous and the new states are passed in <see cref="ValueChange{T}"/>
    /// </summary>
    public event Func<ValueChange<PlugState>, Task> OnStateChangeAsync = _ => Task.CompletedTask;

    /// <summary>
    /// Raised on every report of the load power, even if the value has not changed. The previous and the new values are passed in <see cref="ValueChange{T}"/>
    /// </summary>
    public event Func<ValueChange<float>, Task> OnLoadPowerChangeAsync = _ => Task.CompletedTask;

    /// <summary>
    /// Raised on every report of the link quality, even if the value has not changed. The previous and the new values are passed in <see cref="ValueChange{T}"/>
    /// </summary>
    public event Func<ValueChange<byte>, Task> OnLinkQualityChangeAsync = _ => Task.CompletedTask;

    /// <summary>
    /// Raised on every report of the chip temperature, even if the value has not changed. The previous and the new values are passed in <see cref="ValueChange{T}"/>
    /// </summary>
    public event Func<ValueChange<byte>, Task> OnChipTemperatureChangeAsync = _ => Task.CompletedTask;

    public XiaomiMiSmartPowerPlugCN(string deviceId, int shortId, ILoggerFactory loggerFactory) : base(loggerFactory)
    {
        DeviceId = deviceId;
        ShortId = shortId;
    }

    void IProtocolMappedManageableDevice.SetMqttTransport(IMqttTransport mqttTransport) => _zigBeeTransport = new ZigBeeTransport(mqttTransport);

    void IProtocolMappedGateway2ManageableDevice.SetGateway2Writer(IGateway2Writer writer) => _gateway2 = writer;

    private protected override void ConfigureProtocolMap(ProtocolDeviceMap map)
    {
        map.XiaomiGateway2("status", value =>
        {
            switch (value.ReadString())
            {
                case "on": UpdateState(PlugState.On); break;
                case "off": UpdateState(PlugState.Off); break;
            }
        });
        map.XiaomiGateway2("load_power", value => { if (TryGetGateway2Float(value, out var power)) UpdateLoadPower(power); });
        map.XiaomiGateway2("power_consumed", value => { if (TryGetGateway2Float(value, out var consumed)) PowerConsumed = (int)consumed; });
        map.XiaomiGateway2("inuse", value => { if (TryGetGateway2Float(value, out var inuse)) Inuse = (int)inuse; });
        map.XiaomiGateway2("voltage", value => Voltage = value.ReadInt32() / 1000f);

        // Order of the initial properties matters, the gateway answers in the same order
        map.LumiMqtt(STATE_RES_NAME, "neutral_0",
            value =>
            {
                switch (value.ReadInt32())
                {
                    case 0: UpdateState(PlugState.Off); break;
                    case 1: UpdateState(PlugState.On); break;
                }
            },
            value =>
            {
                if (value is not JsonValue json || !json.TryGetValue<string>(out var status)) return;
                switch (status)
                {
                    case "off": _state = PlugState.Off; break;
                    case "on": _state = PlugState.On; break;
                }
            });
        map.LumiMqtt("0.12.85", "load_power",
            value => UpdateLoadPower(value.ReadSingle()),
            value => LoadPower = value.ReadSingle());
        map.LumiMqttInitial("max_power", value => MaxPower = value.GetValue<int>());
        map.LumiMqtt("8.0.2007", "lqi",
            value => SetAndRaise(nameof(OnLinkQualityChangeAsync), LinkQuality, () => LinkQuality = value.ReadByte(), OnLinkQualityChangeAsync),
            value => LinkQuality = checked((byte)value.GetValue<int>()));
        map.LumiMqtt("8.0.2006", "chip_temperature",
            value => SetAndRaise(nameof(OnChipTemperatureChangeAsync), ChipTemperature, () => ChipTemperature = value.ReadByte(), OnChipTemperatureChangeAsync),
            value => ChipTemperature = checked((byte)value.GetValue<int>()));
    }


    /// <inheritdoc cref="PowerOnAsync"/>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task PowerOnAsync(CancellationToken cancellationToken = default) => SetStateAsync(PlugState.On, cancellationToken);

    /// <summary>Sets power through Lumi MQTT and waits for a matching device write_ack. A timeout means the outcome is unknown.</summary>
    public Task SetStateConfirmedAsync(PlugState state, CancellationToken cancellationToken = default)
    {
        if (state is not (PlugState.On or PlugState.Off))
            throw new ArgumentOutOfRangeException(nameof(state));
        if (_zigBeeTransport is null)
            throw new NotSupportedException("Confirmed power commands require a Lumi MQTT gateway.");
        return _zigBeeTransport.SendConfirmedWriteCommandAsync(DeviceId, STATE_RES_NAME, (int)state, cancellationToken);
    }



    /// <inheritdoc cref="PowerOffAsync"/>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task PowerOffAsync(CancellationToken cancellationToken = default) => SetStateAsync(PlugState.Off, cancellationToken);


    /// <inheritdoc cref="ToggleStateAsync"/>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task ToggleStateAsync(CancellationToken cancellationToken = default) => SetStateAsync(State == PlugState.On ? PlugState.Off : PlugState.On, cancellationToken);


    /// <inheritdoc cref="SetPowerMemoryStateAsync"/>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public async Task SetPowerMemoryStateAsync(PowerMemoryState state, CancellationToken cancellationToken = default)
    {
        await SendMqttWriteCommandAsync(POWER_ON_STATE_RES_NAME, (int)state, cancellationToken).ConfigureAwait(false);
    }


    /// <inheritdoc cref="SetChargeProtectionAsync"/>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public async Task SetChargeProtectionAsync(ChargeProtect state, CancellationToken cancellationToken = default)
    {
        await SendMqttWriteCommandAsync(CHARGE_PROTECTION_RES_NAME, (int)state, cancellationToken).ConfigureAwait(false);
    }


    /// <inheritdoc cref="SetLedStateAsync"/>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public async Task SetLedStateAsync(LedState state, CancellationToken cancellationToken = default)
    {
        await SendMqttWriteCommandAsync(LED_STATE_RES_NAME, (int)state, cancellationToken).ConfigureAwait(false);
    }

    private async Task SetStateAsync(PlugState state, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_gateway2 is not null)
        {
            await _gateway2.WriteAsync(DeviceId, XIAOMI_GATEWAY2_MODEL, ("status", state == PlugState.On ? "on" : "off")).ConfigureAwait(false);
            return;
        }

        await SendMqttWriteCommandAsync(STATE_RES_NAME, (int)state, cancellationToken).ConfigureAwait(false);
    }

    private async Task SendMqttWriteCommandAsync(string resource, int value, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_zigBeeTransport is null)
            throw new NotSupportedException(_gateway2 is null
                ? $"Device '{DeviceId}' has not been connected to a gateway, it cannot accept commands."
                : $"This command of device '{DeviceId}' is supported only on Lumi MQTT gateways (Multimode Gateway, Aqara Hub E1).");

        await _zigBeeTransport.SendWriteCommandAsync(DeviceId, resource, value, cancellationToken).ConfigureAwait(false);
    }


    private void UpdateState(PlugState state)
    {
        var previous = State;
        if (state == previous)
        {
            _state = state;
            return;
        }

        SetAndRaise(nameof(OnStateChangeAsync), previous, () => _state = state, OnStateChangeAsync);
    }

    private void UpdateLoadPower(float value) => SetAndRaise(nameof(OnLoadPowerChangeAsync), LoadPower, () => LoadPower = value, OnLoadPowerChangeAsync);



    public override string ToString()
    {
        if (IsInitializedFor(DeviceProtocol.XiaomiGateway2))
            return $"Device: {MARKET_MODEL} {Model ?? XIAOMI_GATEWAY2_MODEL} {DeviceId}, State: {State}, Inuse: {Inuse}, " +
                   $"Load Power: {LoadPower}W, Power Consumed: {PowerConsumed}, Voltage: {Voltage}V";

        if (IsInitializedFor(DeviceProtocol.LumiMqtt))
            return $"Device: {MARKET_MODEL} {Model ?? LUMI_MQTT_MODEL} {DeviceId}, State: {State}, Load Power: {LoadPower}W, " +
                   $"Max Power: {MaxPower}W, ChipTemperature: {ChipTemperature}°C, LinkQuality: {LinkQuality}";

        return $"Device: {MARKET_MODEL} {DeviceId}";
    }
}
