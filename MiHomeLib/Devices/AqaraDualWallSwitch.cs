using MiHomeLib.Protocols;
using MiHomeLib.XiaomiGateway2;
using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiHomeLib.MqttGateway;

namespace MiHomeLib.Devices;

/// <summary>QBKG03LM wired wall switch with two buttons, no neutral, shared by Xiaomi Gateway 2 and Lumi MQTT gateways.</summary>
[ProtocolDeviceModel(DeviceProtocol.XiaomiGateway2, XIAOMI_GATEWAY2_MODEL)]
[ProtocolDeviceModel(DeviceProtocol.LumiMqtt, LUMI_MQTT_MODEL)]
public sealed class AqaraDualWallSwitch : ProtocolMappedDeviceBase, IProtocolMappedManageableDevice, IProtocolMappedGateway2ManageableDevice
{
    public const string MARKET_MODEL = "QBKG03LM";
    public const string XIAOMI_GATEWAY2_MODEL = "ctrl_neutral2";
    public const string LUMI_MQTT_MODEL = "lumi.ctrl_neutral2";

    public enum Button
    {
        Left,
        Right,
        Both,
    }

    public enum SwitchChannelState { Unknown = -1, Off = 0, On = 1 }

    public enum ClickArg
    {
        SingleClick = 1,
        DoubleClick = 2,
        LongPressHold = 16,
        LongPressRelease = 17,
    }

    private const string LEFT_CHANNEL_RES_NAME = "4.1.85";
    private const string RIGHT_CHANNEL_RES_NAME = "4.2.85";
    private const string LEFT_WIRELESS_RES_NAME = "4.10.85";
    private const string RIGHT_WIRELESS_RES_NAME = "4.11.85";
    private const string LED_RES_NAME = "8.0.2032";

    private ZigBeeTransport _zigBeeTransport;
    private IGateway2Writer _gateway2;
    private string _statusLeft = "idle";
    private string _statusRight = "idle";
    private SwitchChannelState _leftChannel = SwitchChannelState.Unknown;
    private SwitchChannelState _rightChannel = SwitchChannelState.Unknown;

    public override string DeviceId { get; }
    public int ShortId { get; }

    /// <summary>
    /// State of the left channel ("on"/"off"), "idle" until the first report
    /// </summary>
    [Obsolete("Use LeftChannel. String statuses will be removed in 4.0")]
    public string StatusLeft { get => _statusLeft; private set => _statusLeft = value; }

    /// <summary>
    /// State of the right channel ("on"/"off"), "idle" until the first report
    /// </summary>
    [Obsolete("Use RightChannel. String statuses will be removed in 4.0")]
    public string StatusRight { get => _statusRight; private set => _statusRight = value; }

    /// <summary>Latest known state of the left channel.</summary>
    public SwitchChannelState LeftChannel => _leftChannel;

    /// <summary>Latest known state of the right channel.</summary>
    public SwitchChannelState RightChannel => _rightChannel;

    /// <summary>
    /// Raised on every report of the left channel, the new state is passed as an argument
    /// </summary>
    public event Func<string, Task> OnSwitchChannelLeftAsync = _ => Task.CompletedTask;

    /// <summary>
    /// Raised on every report of the right channel, the new state is passed as an argument
    /// </summary>
    public event Func<string, Task> OnSwitchChannelRightAsync = _ => Task.CompletedTask;

    /// <summary>
    /// Raised when a button is pressed, reported by Lumi MQTT gateways only.
    /// Useful in wireless mode, when the button does not switch its channel
    /// </summary>
    public event Func<Button, ClickArg, Task> OnButtonClickAsync = (_, _) => Task.CompletedTask;

    public AqaraDualWallSwitch(string deviceId, int shortId, ILoggerFactory loggerFactory) : base(loggerFactory)
    {
        DeviceId = deviceId;
        ShortId = shortId;
    }

    void IProtocolMappedManageableDevice.SetMqttTransport(IMqttTransport mqttTransport) => _zigBeeTransport = new ZigBeeTransport(mqttTransport);

    void IProtocolMappedGateway2ManageableDevice.SetGateway2Writer(IGateway2Writer writer) => _gateway2 = writer;

    private protected override void ConfigureProtocolMap(ProtocolDeviceMap map)
    {
        map.XiaomiGateway2("channel_0", value => UpdateLeft(value.ReadString()));
        map.XiaomiGateway2("channel_1", value => UpdateRight(value.ReadString()));

        map.LumiMqtt(LEFT_CHANNEL_RES_NAME, "neutral_0",
            value => UpdateMqttChannel(value.ReadInt32(), Button.Left),
            value => SetInitialChannel(value, ref _statusLeft, ref _leftChannel));
        map.LumiMqtt(RIGHT_CHANNEL_RES_NAME, "neutral_1",
            value => UpdateMqttChannel(value.ReadInt32(), Button.Right),
            value => SetInitialChannel(value, ref _statusRight, ref _rightChannel));
        map.LumiMqtt("13.1.85", value => RaiseClick(Button.Left, value));
        map.LumiMqtt("13.2.85", value => RaiseClick(Button.Right, value));
        map.LumiMqtt("13.5.85", value => RaiseClick(Button.Both, value));
        // Settings are confirmed by reports after they are written, nothing to update
        map.LumiMqtt(LEFT_WIRELESS_RES_NAME, _ => { });
        map.LumiMqtt(RIGHT_WIRELESS_RES_NAME, _ => { });
        map.LumiMqtt(LED_RES_NAME, _ => { });
    }

    [Obsolete("Use ChannelLeftPowerOnAsync. Synchronous methods will be removed in 4.0; from synchronous code call ChannelLeftPowerOnAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public void ChannelLeftPowerOn() => RunSync(() => ChannelLeftPowerOnAsync());

    /// <inheritdoc cref="ChannelLeftPowerOn"/>
    public Task ChannelLeftPowerOnAsync() => SetChannelAsync(Button.Left, true);
    [Obsolete("Use ChannelLeftPowerOffAsync. Synchronous methods will be removed in 4.0; from synchronous code call ChannelLeftPowerOffAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public void ChannelLeftPowerOff() => RunSync(() => ChannelLeftPowerOffAsync());

    /// <inheritdoc cref="ChannelLeftPowerOff"/>
    public Task ChannelLeftPowerOffAsync() => SetChannelAsync(Button.Left, false);
    [Obsolete("Use ChannelRightPowerOnAsync. Synchronous methods will be removed in 4.0; from synchronous code call ChannelRightPowerOnAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public void ChannelRightPowerOn() => RunSync(() => ChannelRightPowerOnAsync());

    /// <inheritdoc cref="ChannelRightPowerOn"/>
    public Task ChannelRightPowerOnAsync() => SetChannelAsync(Button.Right, true);
    [Obsolete("Use ChannelRightPowerOffAsync. Synchronous methods will be removed in 4.0; from synchronous code call ChannelRightPowerOffAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public void ChannelRightPowerOff() => RunSync(() => ChannelRightPowerOffAsync());

    /// <inheritdoc cref="ChannelRightPowerOff"/>
    public Task ChannelRightPowerOffAsync() => SetChannelAsync(Button.Right, false);

    /// <summary>
    /// In wireless mode the button only raises <see cref="OnButtonClickAsync"/> and does not switch its channel.
    /// Supported by Lumi MQTT gateways only
    /// </summary>
    [Obsolete("Use SetWirelessModeAsync. Synchronous methods will be removed in 4.0; from synchronous code call SetWirelessModeAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public void SetWirelessMode(Button button, bool wireless) => RunSync(() => SetWirelessModeAsync(button, wireless));

    /// <inheritdoc cref="SetWirelessMode"/>
    public Task SetWirelessModeAsync(Button button, bool wireless)
    {
        try
        {
            var resource = button switch
            {
                Button.Left => LEFT_WIRELESS_RES_NAME,
                Button.Right => RIGHT_WIRELESS_RES_NAME,
                _ => throw new ArgumentException("Wireless mode is set for the left or the right button", nameof(button)),
            };

            SendMqttWriteCommand(resource, wireless ? 1 : 0);
            return Task.CompletedTask;
        }
        catch (Exception exception) { return Task.FromException(exception); }
    }

    /// <summary>
    /// Supported by Lumi MQTT gateways only
    /// </summary>
    [Obsolete("Use SetLedAsync. Synchronous methods will be removed in 4.0; from synchronous code call SetLedAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public void SetLed(bool enabled) => RunSync(() => SetLedAsync(enabled));

    /// <inheritdoc cref="SetLed"/>
    public Task SetLedAsync(bool enabled)
    {
        try
        {
            SendMqttWriteCommand(LED_RES_NAME, enabled ? 1 : 0);
            return Task.CompletedTask;
        }
        catch (Exception exception) { return Task.FromException(exception); }
    }

    private async Task SetChannelAsync(Button button, bool on)
    {
        if (_gateway2 is not null)
        {
            var channel = button == Button.Left ? "channel_0" : "channel_1";
            await _gateway2.WriteAsync(DeviceId, XIAOMI_GATEWAY2_MODEL, (channel, on ? "on" : "off")).ConfigureAwait(false);
            return;
        }

        SendMqttWriteCommand(button == Button.Left ? LEFT_CHANNEL_RES_NAME : RIGHT_CHANNEL_RES_NAME, on ? 1 : 0);
    }

    private void SendMqttWriteCommand(string resource, int value)
    {
        if (_zigBeeTransport is null)
            throw new NotSupportedException(_gateway2 is null
                ? $"Device '{DeviceId}' has not been connected to a gateway, it cannot accept commands."
                : $"This command of device '{DeviceId}' is supported only on Lumi MQTT gateways (Multimode Gateway, Aqara Hub E1).");

        _zigBeeTransport.SendWriteCommand(DeviceId, resource, value);
    }

    // The gateway may answer with "on"/"off" or with 1/0
    private void SetInitialChannel(JsonNode value, ref string legacy, ref SwitchChannelState state)
    {
        if (value is JsonValue textValue && textValue.TryGetValue<string>(out var text))
        {
            legacy = text;
            ApplyChannelState(text, ref state);
        }
        else if (value is JsonValue numberValue && numberValue.TryGetValue<int>(out var number))
        {
            legacy = number == 1 ? "on" : "off";
            ApplyChannelState(number is 0 or 1 ? legacy : null, ref state);
        }
        else
        {
            legacy = "idle";
            ApplyChannelState(null, ref state);
        }
    }

    private void ApplyChannelState(string status, ref SwitchChannelState state)
    {
        switch (status)
        {
            case "on": state = SwitchChannelState.On; break;
            case "off": state = SwitchChannelState.Off; break;
            default: _logger.LogWarning("Unexpected channel state for device '{DeviceId}'.", DeviceId); break;
        }
    }

    private void UpdateMqttChannel(int value, Button button)
    {
        var legacy = value == 1 ? "on" : "off";
        if (button == Button.Left) UpdateLeft(legacy, value is 0 or 1);
        else UpdateRight(legacy, value is 0 or 1);
    }

    private void RaiseClick(Button button, JsonElement value)
    {
        var code = value.ReadInt32();
        if (!Enum.IsDefined(typeof(ClickArg), code))
        {
            _logger.LogWarning("Click code '{Code}' of button {Button} is not supported yet. Please contribute to support.", code, button);
            return;
        }

        RaiseEvent(nameof(OnButtonClickAsync), OnButtonClickAsync, button, (ClickArg)code);
    }

    private void UpdateLeft(string status, bool recognized = true)
    {
        _statusLeft = status;
        ApplyChannelState(recognized ? status : null, ref _leftChannel);
        RaiseEvent(nameof(OnSwitchChannelLeftAsync), OnSwitchChannelLeftAsync, status);
    }

    private void UpdateRight(string status, bool recognized = true)
    {
        _statusRight = status;
        ApplyChannelState(recognized ? status : null, ref _rightChannel);
        RaiseEvent(nameof(OnSwitchChannelRightAsync), OnSwitchChannelRightAsync, status);
    }

    public override string ToString()
    {
        var model = Model ?? XIAOMI_GATEWAY2_MODEL;
        return $"Device: {MARKET_MODEL} {model} {DeviceId}, Left: {_statusLeft}, Right: {_statusRight}";
    }
}
