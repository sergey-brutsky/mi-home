using MiHomeLib.Protocols;
using MiHomeLib.XiaomiGateway2;
using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiHomeLib.MqttGateway;

namespace MiHomeLib.Devices;

/// <summary>QBKG03LM wired wall switch with two buttons, no neutral, shared by Xiaomi Gateway 2 and Lumi MQTT gateways.</summary>
[ProtocolDeviceModel(DeviceProtocol.XiaomiGateway2, XIAOMI_GATEWAY2_MODEL)]
[ProtocolDeviceModel(DeviceProtocol.LumiMqtt, LUMI_MQTT_MODEL)]
public sealed class AqaraDualWallSwitch : ProtocolMappedDeviceBase, IProtocolMappedManageableDevice, IProtocolMappedGateway2ManageableDevice
{
    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "QBKG03LM";
    /// <summary>Model ID reported by Xiaomi Gateway 2.</summary>
    public const string XIAOMI_GATEWAY2_MODEL = "ctrl_neutral2";
    /// <summary>Model ID reported by Lumi MQTT gateways.</summary>
    public const string LUMI_MQTT_MODEL = "lumi.ctrl_neutral2";

    /// <summary>Buttons that a click report can identify.</summary>
    public enum Button
    {
        /// <summary>Left button.</summary>
        Left,
        /// <summary>Right button.</summary>
        Right,
        /// <summary>Both buttons.</summary>
        Both,
    }

    /// <summary>States reported for a switch channel.</summary>
    public enum SwitchChannelState
    {
        /// <summary>No recognized state has been reported.</summary>
        Unknown = -1,
        /// <summary>The output is off.</summary>
        Off = 0,
        /// <summary>The output is on.</summary>
        On = 1
    }

    /// <summary>Types of button actions reported by the device.</summary>
    public enum ClickArg
    {
        /// <summary>One click.</summary>
        SingleClick = 1,
        /// <summary>Two clicks in succession.</summary>
        DoubleClick = 2,
        /// <summary>A button was pressed and held.</summary>
        LongPressHold = 16,
        /// <summary>A held button was released.</summary>
        LongPressRelease = 17,
    }

    private const string LEFT_CHANNEL_RES_NAME = "4.1.85";
    private const string RIGHT_CHANNEL_RES_NAME = "4.2.85";
    private const string LEFT_WIRELESS_RES_NAME = "4.10.85";
    private const string RIGHT_WIRELESS_RES_NAME = "4.11.85";
    private const string LED_RES_NAME = "8.0.2032";

    private IGateway2Writer? _gateway2;
    private string _statusLeft = "idle";
    private string _statusRight = "idle";
    private SwitchChannelState _leftChannel = SwitchChannelState.Unknown;
    private SwitchChannelState _rightChannel = SwitchChannelState.Unknown;

    /// <inheritdoc/>
    public override string DeviceId { get; }
    /// <summary>Short identifier supplied when the device is discovered.</summary>
    public int ShortId { get; }



    /// <summary>Latest known state of the left channel.</summary>
    public SwitchChannelState LeftChannel => _leftChannel;

    /// <summary>Latest known state of the right channel.</summary>
    public SwitchChannelState RightChannel => _rightChannel;

    /// <summary>
    /// Raised on every report of the left channel; the previous and the new states are passed in <see cref="ValueChange{T}"/>
    /// </summary>
    public event Func<ValueChange<SwitchChannelState>, Task> OnSwitchChannelLeftAsync = _ => Task.CompletedTask;

    /// <summary>
    /// Raised on every report of the right channel; the previous and the new states are passed in <see cref="ValueChange{T}"/>
    /// </summary>
    public event Func<ValueChange<SwitchChannelState>, Task> OnSwitchChannelRightAsync = _ => Task.CompletedTask;

    /// <summary>
    /// Raised when a button is pressed, reported by Lumi MQTT gateways only.
    /// Useful in wireless mode, when the button does not switch its channel
    /// </summary>
    public event Func<Button, ClickArg, Task> OnButtonClickAsync = (_, _) => Task.CompletedTask;

    /// <summary>Creates the device with its identifiers and logger factory.</summary>
    public AqaraDualWallSwitch(string deviceId, int shortId, ILoggerFactory loggerFactory) : base(loggerFactory)
    {
        DeviceId = deviceId;
        ShortId = shortId;
    }

    void IProtocolMappedManageableDevice.SetMqttTransport(IMqttTransport mqttTransport) => AttachMqttTransport(mqttTransport);

    void IProtocolMappedGateway2ManageableDevice.SetGateway2Writer(IGateway2Writer writer) => _gateway2 = writer;

    internal override bool HasReadableGateway2State => true;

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


    /// <summary>Turns the left channel on.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task ChannelLeftPowerOnAsync(CancellationToken cancellationToken = default) => SetChannelAsync(Button.Left, true, cancellationToken);

    /// <summary>Turns the left channel off.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task ChannelLeftPowerOffAsync(CancellationToken cancellationToken = default) => SetChannelAsync(Button.Left, false, cancellationToken);

    /// <summary>Turns the right channel on.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task ChannelRightPowerOnAsync(CancellationToken cancellationToken = default) => SetChannelAsync(Button.Right, true, cancellationToken);

    /// <summary>Turns the right channel off.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public Task ChannelRightPowerOffAsync(CancellationToken cancellationToken = default) => SetChannelAsync(Button.Right, false, cancellationToken);


    /// <summary>Sets whether the left or the right button works in wireless mode.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public async Task SetWirelessModeAsync(Button button, bool wireless, CancellationToken cancellationToken = default)
    {
        var resource = button switch
        {
            Button.Left => LEFT_WIRELESS_RES_NAME,
            Button.Right => RIGHT_WIRELESS_RES_NAME,
            _ => throw new ArgumentException("Wireless mode is set for the left or the right button", nameof(button)),
        };

        await SendMqttWriteCommandAsync(resource, wireless ? 1 : 0, cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Enables or disables the LED of the switch.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public async Task SetLedAsync(bool enabled, CancellationToken cancellationToken = default)
    {
        await SendMqttWriteCommandAsync(LED_RES_NAME, enabled ? 1 : 0, cancellationToken).ConfigureAwait(false);
    }

    private async Task SetChannelAsync(Button button, bool on, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_gateway2 is not null)
        {
            var channel = button == Button.Left ? "channel_0" : "channel_1";
            await _gateway2.WriteAsync(DeviceId, XIAOMI_GATEWAY2_MODEL, cancellationToken, (channel, on ? "on" : "off")).ConfigureAwait(false);
            return;
        }

        await SendMqttWriteCommandAsync(button == Button.Left ? LEFT_CHANNEL_RES_NAME : RIGHT_CHANNEL_RES_NAME, on ? 1 : 0,
            cancellationToken).ConfigureAwait(false);
    }

    private async Task SendMqttWriteCommandAsync(string resource, int value, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var transport = RequireZigBee(_gateway2 is null
            ? $"Device '{DeviceId}' has not been connected to a gateway, it cannot accept commands."
            : $"This command of device '{DeviceId}' is supported only on Lumi MQTT gateways (Multimode Gateway, Aqara Hub E1).");
        await transport.SendWriteCommandAsync(DeviceId, resource, value, cancellationToken).ConfigureAwait(false);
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

    private void ApplyChannelState(string? status, ref SwitchChannelState state)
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
            _logger.Log(LevelForUnsupportedValue($"{button}:{code}"),
                "Click code '{Code}' of button {Button} is not supported yet. Please contribute to support.", code, button);
            return;
        }

        RaiseEvent(nameof(OnButtonClickAsync), OnButtonClickAsync, button, (ClickArg)code);
    }

    private void UpdateLeft(string status, bool recognized = true)
    {
        _statusLeft = status;
        SetAndRaise(nameof(OnSwitchChannelLeftAsync), _leftChannel,
            () => { ApplyChannelState(recognized ? status : null, ref _leftChannel); return _leftChannel; },
            OnSwitchChannelLeftAsync);
    }

    private void UpdateRight(string status, bool recognized = true)
    {
        _statusRight = status;
        SetAndRaise(nameof(OnSwitchChannelRightAsync), _rightChannel,
            () => { ApplyChannelState(recognized ? status : null, ref _rightChannel); return _rightChannel; },
            OnSwitchChannelRightAsync);
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        var model = Model ?? XIAOMI_GATEWAY2_MODEL;
        return $"Device: {MARKET_MODEL} {model} {DeviceId}, Left: {_statusLeft}, Right: {_statusRight}";
    }
}
