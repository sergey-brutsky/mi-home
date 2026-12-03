using System.Threading;
using MiHomeLib.Protocols;
using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using FluentAssertions;
using MiHomeLib;
using MiHomeLib.Devices;
using MiHomeLib.Helpers;
using Moq;
using Xunit;
using static MiHomeLib.Devices.AqaraDualWallSwitch;

namespace MiHomeUnitTests.Devices.Mqtt;

public class AqaraDualWallSwitchTests : MqttDeviceTestBase
{
    [Fact]
    public void Disposing_From_Channel_Handler_Suppresses_Following_Button_Event()
    {
        using var sw = CreateSwitch();
        var clicks = 0;
        sw.OnSwitchChannelLeftAsync += _ => { sw.Dispose(); return Task.CompletedTask; };
        sw.OnButtonClickAsync += (_, _) => { clicks++; return Task.CompletedTask; };

        sw.ParseData("[{\"res_name\":\"4.1.85\",\"value\":1},{\"res_name\":\"13.1.85\",\"value\":1}]");

        clicks.Should().Be(0);
    }

    private AqaraDualWallSwitch CreateSwitch()
    {
        var sw = CreateLumiProtocolDevice<AqaraDualWallSwitch>(LUMI_MQTT_MODEL);
        ((IProtocolMappedManageableDevice)sw).SetMqttTransport(_mqttTransport.Object);
        return sw;
    }

    private string Write(string did, string resource, int value) =>
        $"{{\"cmd\":\"write\",\"did\":\"{did}\",\"params\":[{{\"res_name\":\"{resource}\",\"value\":{value}}}]}}";

    [Fact]
    public void Initial_Channels_Accept_Strings_And_Numbers()
    {
        var sw = CreateSwitch();
        sw.GetInitialPropertyNames().Should().Equal("neutral_0", "neutral_1");

        sw.SetInitialProperties([JsonValue.Create("on"), JsonValue.Create(0)]);

        (sw.LeftChannel, sw.RightChannel).Should().Be((SwitchChannelState.On, SwitchChannelState.Off));
    }

    [Fact]
    public void Channel_Reports_Update_State_And_Raise_Events()
    {
        var sw = CreateSwitch();
        var left = new List<ValueChange<SwitchChannelState>>();
        var right = new List<ValueChange<SwitchChannelState>>();
        (sw.LeftChannel, sw.RightChannel).Should().Be((SwitchChannelState.Unknown, SwitchChannelState.Unknown));
        sw.OnSwitchChannelLeftAsync += x => { left.Add(x); return Task.CompletedTask; };
        sw.OnSwitchChannelRightAsync += x => { right.Add(x); return Task.CompletedTask; };
        var receivedAt = new DateTime(2026, 12, 2, 12, 34, 56, DateTimeKind.Utc);

        MessageReception.Run(receivedAt, () =>
            sw.ParseData("[{\"res_name\":\"4.1.85\",\"value\":1},{\"res_name\":\"4.2.85\",\"value\":0}]"));

        left.Should().Equal(new ValueChange<SwitchChannelState>(SwitchChannelState.Unknown, SwitchChannelState.On, receivedAt));
        right.Should().Equal(new ValueChange<SwitchChannelState>(SwitchChannelState.Unknown, SwitchChannelState.Off, receivedAt));
        (sw.LeftChannel, sw.RightChannel).Should().Be((SwitchChannelState.On, SwitchChannelState.Off));

        MessageReception.Run(receivedAt.AddSeconds(1), () => sw.ParseData("[{\"res_name\":\"4.1.85\",\"value\":99}]"));

        sw.LeftChannel.Should().Be(SwitchChannelState.On);
        left.Should().HaveCount(2);
        left[1].Previous.Should().Be(SwitchChannelState.On);
        left[1].Current.Should().Be(SwitchChannelState.On, "an unknown report leaves the typed state unchanged");
        left[1].TimestampUtc.Should().Be(receivedAt.AddSeconds(1));
        sw.ToString().Should().Be(
            $"Device: QBKG03LM {LUMI_MQTT_MODEL} {sw.DeviceId}, Left: off, Right: off",
            "the legacy string status still reflects the last report");
    }

    [Theory]
    [InlineData("13.1.85", 1, Button.Left, ClickArg.SingleClick)]
    [InlineData("13.2.85", 2, Button.Right, ClickArg.DoubleClick)]
    [InlineData("13.5.85", 1, Button.Both, ClickArg.SingleClick)]
    [InlineData("13.1.85", 16, Button.Left, ClickArg.LongPressHold)]
    [InlineData("13.2.85", 17, Button.Right, ClickArg.LongPressRelease)]
    public void Button_Reports_Raise_OnButtonClick(string resource, int code, Button button, ClickArg click)
    {
        var sw = CreateSwitch();
        var raised = new List<(Button, ClickArg)>();
        sw.OnButtonClickAsync += (b, c) => { raised.Add((b, c)); return Task.CompletedTask; };

        sw.ParseData($"[{{\"res_name\":\"{resource}\",\"value\":{code}}}]");

        raised.Should().Equal((button, click));
    }

    [Fact]
    public async Task Commands_Are_Written_To_Their_Resources_Async()
    {
        var sw = CreateSwitch();

        await sw.ChannelLeftPowerOnAsync();
        await sw.ChannelLeftPowerOffAsync();
        await sw.ChannelRightPowerOnAsync();
        await sw.ChannelRightPowerOffAsync();
        await sw.SetWirelessModeAsync(Button.Left, true);
        await sw.SetWirelessModeAsync(Button.Right, false);
        await sw.SetLedAsync(true);

        _mqttTransport.Verify(x => x.SendMessageAsync(Write(sw.DeviceId, "4.1.85", 1), It.IsAny<CancellationToken>()), Times.Once);
        _mqttTransport.Verify(x => x.SendMessageAsync(Write(sw.DeviceId, "4.1.85", 0), It.IsAny<CancellationToken>()), Times.Once);
        _mqttTransport.Verify(x => x.SendMessageAsync(Write(sw.DeviceId, "4.2.85", 1), It.IsAny<CancellationToken>()), Times.Once);
        _mqttTransport.Verify(x => x.SendMessageAsync(Write(sw.DeviceId, "4.2.85", 0), It.IsAny<CancellationToken>()), Times.Once);
        _mqttTransport.Verify(x => x.SendMessageAsync(Write(sw.DeviceId, "4.10.85", 1), It.IsAny<CancellationToken>()), Times.Once);
        _mqttTransport.Verify(x => x.SendMessageAsync(Write(sw.DeviceId, "4.11.85", 0), It.IsAny<CancellationToken>()), Times.Once);
        _mqttTransport.Verify(x => x.SendMessageAsync(Write(sw.DeviceId, "8.0.2032", 1), It.IsAny<CancellationToken>()), Times.Once);
    }
}
