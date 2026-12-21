using MiHomeLib.Protocols;
using System;
using System.Threading.Tasks;
using FluentAssertions;
using MiHomeLib;
using MiHomeLib.Devices;
using MiHomeLib.Helpers;
using Xunit;
using static MiHomeLib.Devices.AqaraDualWallSwitch;

namespace MiHomeUnitTests.Devices.Gateway2;

public class AqaraDualWallSwitchTests : Gateway2DeviceTestBase
{
    private const string Sid = "158d0001a1b2c3";
    private readonly AqaraDualWallSwitch _switch;
    private readonly Moq.Mock<MiHomeLib.XiaomiGateway2.IGateway2Writer> _writer = new();

    public AqaraDualWallSwitchTests()
    {
        Assert.True(ProtocolDeviceRegistry.TryCreate(
            DeviceProtocol.XiaomiGateway2, AqaraDualWallSwitch.XIAOMI_GATEWAY2_MODEL, Sid, 1234, _loggerFactory, out var device));
        _switch = Assert.IsType<AqaraDualWallSwitch>(device);
    }

    [Fact]
    public void Channels_Start_Idle()
    {
        (_switch.LeftChannel, _switch.RightChannel).Should().Be((SwitchChannelState.Unknown, SwitchChannelState.Unknown));
    }

    [Fact]
    public void Left_Channel_Report_Updates_State_And_Raises_Event()
    {
        ValueChange<SwitchChannelState> change = default;
        _switch.OnSwitchChannelLeftAsync += x => { change = x; return Task.CompletedTask; };
        var receivedAt = new DateTime(2026, 12, 2, 10, 11, 12, DateTimeKind.Utc);

        MessageReception.Run(receivedAt, () => _switch.ParseData("{\"channel_0\":\"on\"}"));

        change.Previous.Should().Be(SwitchChannelState.Unknown);
        change.Current.Should().Be(SwitchChannelState.On);
        change.TimestampUtc.Should().Be(receivedAt);
        _switch.LeftChannel.Should().Be(SwitchChannelState.On);
        _switch.RightChannel.Should().Be(SwitchChannelState.Unknown);
    }

    [Fact]
    public void Right_Channel_Report_Updates_State_And_Raises_Event()
    {
        ValueChange<SwitchChannelState> change = default;
        _switch.OnSwitchChannelRightAsync += x => { change = x; return Task.CompletedTask; };
        var receivedAt = new DateTime(2026, 12, 2, 10, 11, 12, DateTimeKind.Utc);

        MessageReception.Run(receivedAt, () => _switch.ParseData("{\"channel_1\":\"off\"}"));

        change.Previous.Should().Be(SwitchChannelState.Unknown);
        change.Current.Should().Be(SwitchChannelState.Off);
        change.TimestampUtc.Should().Be(receivedAt);
        _switch.RightChannel.Should().Be(SwitchChannelState.Off);
        _switch.ToString().Should().Be($"Device: QBKG03LM ctrl_neutral2 {Sid}, Left: idle, Right: off");
    }

    [Fact]
    public async Task Mqtt_Only_Settings_Are_Not_Supported_On_Gateway2()
    {
        ((IProtocolMappedGateway2ManageableDevice)_switch).SetGateway2Writer(_writer.Object);

        await _switch.Awaiting(x => x.SetLedAsync(true)).Should().ThrowAsync<System.NotSupportedException>();
    }
    [Theory]
    [InlineData(true, true, "channel_0", "on")]
    [InlineData(false, false, "channel_1", "off")]
    public async Task Channel_Commands_Are_Sent_To_Gateway2_Async(bool left, bool on, string channel, string status)
    {
        ((IProtocolMappedGateway2ManageableDevice)_switch).SetGateway2Writer(_writer.Object);

        if (left) { if (on) await _switch.ChannelLeftPowerOnAsync(); else await _switch.ChannelLeftPowerOffAsync(); }
        else { if (on) await _switch.ChannelRightPowerOnAsync(); else await _switch.ChannelRightPowerOffAsync(); }

        _writer.Verify(x => x.WriteAsync(Sid, "ctrl_neutral2", Moq.It.IsAny<System.Threading.CancellationToken>(),
            Moq.It.Is<(string Key, string Value)[]>(d => d.Length == 1 && d[0].Key == channel && d[0].Value == status)), Moq.Times.Once());
    }
}
