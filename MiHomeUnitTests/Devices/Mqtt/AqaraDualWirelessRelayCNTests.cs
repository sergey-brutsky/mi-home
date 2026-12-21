using MiHomeLib.Protocols;
using AutoFixture;
using System;
using System.Collections.Generic;
using System.Text.Json;
using Xunit;
using FluentAssertions;
using Moq;
using System.Threading;
using System.Threading.Tasks;
using MiHomeLib.Devices;
using MiHomeLib.Helpers;
using MiHomeLib;

namespace MiHomeUnitTests.Devices.Mqtt;

public class AqaraDualWirelessRelayCNTests: MqttDeviceTestBase
{
    [Theory]
    [InlineData(1, 0)]
    [InlineData(1, 1)]
    [InlineData(2, 0)]
    [InlineData(2, 1)]
    public async Task Confirmed_Commands_Target_Their_Channel(int channel, int value)
    {
        var commands = _mqttTransport.As<MiHomeLib.MqttGateway.IMqttCommandTransport>();
        commands.Setup(x => x.SendCommandAsync(It.IsAny<string>(), It.IsAny<System.Threading.CancellationToken>())).Returns(Task.CompletedTask);
        using var relay = CreateRelay("confirmed-relay");
        var state = (AqaraDualWirelessRelayCN.ChannelState)value;
        if (channel == 1) await relay.SetChannel1StateConfirmedAsync(state);
        else await relay.SetChannel2StateConfirmedAsync(state);
        var expected = $"{{\"cmd\":\"write\",\"did\":\"confirmed-relay\",\"params\":[{{\"res_name\":\"4.{channel}.85\",\"value\":{value}}}]}}";
        commands.Verify(x => x.SendCommandAsync(expected, It.IsAny<System.Threading.CancellationToken>()), Times.Once);
        _mqttTransport.Verify(x => x.SendMessageAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Confirmed_Command_Waits_And_Propagates_Failure(int channel)
    {
        var commands = _mqttTransport.As<MiHomeLib.MqttGateway.IMqttCommandTransport>();
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        commands.Setup(x => x.SendCommandAsync(It.IsAny<string>(), It.IsAny<System.Threading.CancellationToken>())).Returns(completion.Task);
        using var relay = CreateRelay("confirmed-relay");
        var pending = channel == 1
            ? relay.SetChannel1StateConfirmedAsync(AqaraDualWirelessRelayCN.ChannelState.On)
            : relay.SetChannel2StateConfirmedAsync(AqaraDualWirelessRelayCN.ChannelState.On);
        pending.IsCompleted.Should().BeFalse();
        completion.SetException(new System.TimeoutException("outcome unknown"));
        System.Func<Task> finish = () => pending;
        await finish.Should().ThrowAsync<System.TimeoutException>().WithMessage("outcome unknown");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Confirmed_Command_Rejects_Invalid_State_And_Unsupported_Transport(int channel)
    {
        using var relay = CreateRelay("confirmed-relay");
        void Set(AqaraDualWirelessRelayCN.ChannelState state)
        {
            if (channel == 1) relay.SetChannel1StateConfirmedAsync(state);
            else relay.SetChannel2StateConfirmedAsync(state);
        }
        System.Action invalid = () => Set(AqaraDualWirelessRelayCN.ChannelState.Unknown);
        invalid.Should().Throw<System.ArgumentOutOfRangeException>();
        System.Action unsupported = () => Set(AqaraDualWirelessRelayCN.ChannelState.On);
        unsupported.Should().Throw<System.NotSupportedException>();
    }


    [Fact]
    public async Task Confirmed_Command_Passes_The_Token_To_The_Transport()
    {
        var commands = _mqttTransport.As<MiHomeLib.MqttGateway.IMqttCommandTransport>();
        using var cancellation = new CancellationTokenSource();
        commands.Setup(x => x.SendCommandAsync(It.IsAny<string>(), cancellation.Token)).Returns(Task.CompletedTask);
        using var relay = CreateRelay("token-relay");

        await relay.SetChannel1StateConfirmedAsync(AqaraDualWirelessRelayCN.ChannelState.On, cancellation.Token);

        commands.Verify(x => x.SendCommandAsync(It.IsAny<string>(), cancellation.Token), Times.Once);
    }

    [Fact]
    public async Task Fire_And_Forget_Command_Checks_Cancellation_Before_Sending()
    {
        using var relay = CreateRelay("canceled-relay");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => relay.Channel1PowerOnAsync(new CancellationToken(canceled: true)));

        _mqttTransport.Verify(x => x.SendMessageAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private AqaraDualWirelessRelayCN CreateRelay(string id)
    {
        ProtocolDeviceRegistry.TryCreate(DeviceProtocol.LumiMqtt, AqaraDualWirelessRelayCN.LUMI_MQTT_MODEL,
            id, 0, _loggerFactory, out var device).Should().BeTrue();
        var relay = (AqaraDualWirelessRelayCN)device;
        ((IProtocolMappedManageableDevice)relay).SetMqttTransport(_mqttTransport.Object);
        return relay;
    }

    [Fact]
    public void Both_Channel_Off_Commands_Target_Their_Channel()
    {
        var relay = CreateRelay("off-relay");
        relay.Channel1PowerOffAsync();
        relay.Channel2PowerOffAsync();
        _mqttTransport.Verify(x => x.SendMessageAsync("{\"cmd\":\"write\",\"did\":\"off-relay\",\"params\":[{\"res_name\":\"4.1.85\",\"value\":0}]}", It.IsAny<CancellationToken>()), Times.Once);
        _mqttTransport.Verify(x => x.SendMessageAsync("{\"cmd\":\"write\",\"did\":\"off-relay\",\"params\":[{\"res_name\":\"4.2.85\",\"value\":0}]}", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void Discovery_Initializes_Properties_Without_Events()
    {
        var relay = CreateRelay("relay");
        relay.GetInitialPropertyNames().Should().Equal("channel_0", "channel_1", "load_voltage",
            "load_power", "enable_motor_mode", "lqi", "chip_temperature");
        var events = 0;
        relay.OnChannel1StateChangeAsync += _ => { events++; return Task.CompletedTask; };
        relay.OnVoltageChangeAsync += _ => { events++; return Task.CompletedTask; };
        var values = System.Text.Json.Nodes.JsonNode.Parse("[\"on\",\"off\",230000,42.5,1,120,35]").AsArray();
        relay.SetInitialProperties(System.Linq.Enumerable.ToArray(values));
        relay.DeviceId.Should().Be("relay");
        relay.Channel1.Should().Be(AqaraDualWirelessRelayCN.ChannelState.On);
        relay.Channel2.Should().Be(AqaraDualWirelessRelayCN.ChannelState.Off);
        relay.Voltage.Should().Be(230);
        relay.LoadPower.Should().Be(42.5f);
        relay.Interlock.Should().Be(AqaraDualWirelessRelayCN.InterlockState.Enabled);
        relay.LinkQuality.Should().Be(120);
        relay.ChipTemperature.Should().Be(35);
        events.Should().Be(0);
    }

    [Theory]
    [InlineData("8.0.2007")]
    [InlineData("8.0.2006")]
    public void Diagnostics_Report_Previous_Value_Even_When_Unchanged(string resource)
    {
        var relay = CreateRelay("relay");
        var changes = new List<ValueChange<byte>>();
        if (resource == "8.0.2007")
            relay.OnLinkQualityChangeAsync += value => { changes.Add(value); return Task.CompletedTask; };
        else
            relay.OnChipTemperatureChangeAsync += value => { changes.Add(value); return Task.CompletedTask; };
        var report = JsonSerializer.Serialize(new[] { new { res_name = resource, value = 35 } });
        var first = new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc);
        var second = first.AddSeconds(1);

        MessageReception.Run(first, () => relay.ParseData(report));
        MessageReception.Run(second, () => relay.ParseData(report));

        changes.Should().Equal(
            new ValueChange<byte>(0, 35, first),
            new ValueChange<byte>(35, 35, second));
    }

    [Theory, InlineData("[{\"res_name\":\"4.1.85\",\"value\":1}]")]
    public void Check_OnChannel1StateChange_Event(string data)
    {
        // Arrange
        var relay = CreateRelay(_fixture.Create<string>());
        relay.ParseData(JsonSerializer.Serialize(new[] { new { res_name = "4.1.85", value = (int)(AqaraDualWirelessRelayCN.ChannelState.Off) } }));
        var receivedAt = new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc);
        var changes = new List<ValueChange<AqaraDualWirelessRelayCN.ChannelState>>();
        relay.OnChannel1StateChangeAsync += change => { changes.Add(change); return Task.CompletedTask; };

        // Act
        MessageReception.Run(receivedAt, () => relay.ParseData(data));
        relay.ParseData(data); // this is intentionally

        // Assert
        changes.Should().Equal(new ValueChange<AqaraDualWirelessRelayCN.ChannelState>(
            AqaraDualWirelessRelayCN.ChannelState.Off, AqaraDualWirelessRelayCN.ChannelState.On, receivedAt));
        relay.Channel1.Should().Be(AqaraDualWirelessRelayCN.ChannelState.On);
    }

    [Theory, InlineData("[{\"res_name\":\"4.2.85\",\"value\":1}]")]
    public void Check_OnChannel2StateChange_Event(string data)
    {
        // Arrange
        var relay = CreateRelay(_fixture.Create<string>());
        relay.ParseData(JsonSerializer.Serialize(new[] { new { res_name = "4.2.85", value = (int)(AqaraDualWirelessRelayCN.ChannelState.Off) } }));
        var receivedAt = new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc);
        var changes = new List<ValueChange<AqaraDualWirelessRelayCN.ChannelState>>();
        relay.OnChannel2StateChangeAsync += change => { changes.Add(change); return Task.CompletedTask; };

        // Act
        MessageReception.Run(receivedAt, () => relay.ParseData(data));
        relay.ParseData(data); // this is intentionally

        // Assert
        changes.Should().Equal(new ValueChange<AqaraDualWirelessRelayCN.ChannelState>(
            AqaraDualWirelessRelayCN.ChannelState.Off, AqaraDualWirelessRelayCN.ChannelState.On, receivedAt));
        relay.Channel2.Should().Be(AqaraDualWirelessRelayCN.ChannelState.On);
    }

    [Theory, InlineData("[{\"res_name\":\"0.11.85\",\"value\":212512}]")]
    public void Check_OnVoltageChange_Event(string data)
    {
        // Arrange
        var relay = CreateRelay(_fixture.Create<string>());
        relay.ParseData("[{\"res_name\":\"0.11.85\",\"value\":211000}]");
        var receivedAt = new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc);
        var changes = new List<ValueChange<float>>();
        relay.OnVoltageChangeAsync += change => { changes.Add(change); return Task.CompletedTask; };

        // Act
        MessageReception.Run(receivedAt, () => relay.ParseData(data));

        // Assert
        changes.Should().Equal(new ValueChange<float>(211f, GetMiSpecValue<int>(data) / 1000f, receivedAt));
        relay.Voltage.Should().Be(GetMiSpecValue<int>(data) / 1000f);
    }

    [Theory, InlineData("[{\"res_name\":\"0.12.85\",\"value\":42.2}]")]
    public void Check_OnLoadPowerChange_Event(string data)
    {
        // Arrange
        var relay = CreateRelay(_fixture.Create<string>());
        relay.ParseData("[{\"res_name\":\"0.12.85\",\"value\":12.5}]");
        var receivedAt = new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc);
        var changes = new List<ValueChange<float>>();
        relay.OnLoadPowerChangeAsync += change => { changes.Add(change); return Task.CompletedTask; };

        // Act
        MessageReception.Run(receivedAt, () => relay.ParseData(data));

        // Assert
        changes.Should().Equal(new ValueChange<float>(12.5f, GetMiSpecValue<float>(data), receivedAt));
        relay.LoadPower.Should().Be(GetMiSpecValue<float>(data));
    }

    [Theory, InlineData("[{\"res_name\":\"0.13.85\",\"value\":3163.13}]")]
    public void Check_OnEnergyChange_Event(string data)
    {
        // Arrange
        var relay = CreateRelay(_fixture.Create<string>());
        relay.ParseData("[{\"res_name\":\"0.13.85\",\"value\":100.5}]");
        var receivedAt = new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc);
        var changes = new List<ValueChange<float>>();
        relay.OnEnergyChangeAsync += change => { changes.Add(change); return Task.CompletedTask; };

        // Act
        MessageReception.Run(receivedAt, () => relay.ParseData(data));

        // Assert
        changes.Should().Equal(new ValueChange<float>(100.5f, GetMiSpecValue<float>(data), receivedAt));
        relay.Energy.Should().Be(GetMiSpecValue<float>(data));
    }

    [Theory, InlineData("[{\"res_name\":\"0.14.85\",\"value\":153.24}]")]
    public void Check_OnCurrentChange_Event(string data)
    {
        // Arrange
        var relay = CreateRelay(_fixture.Create<string>());
        relay.ParseData("[{\"res_name\":\"0.14.85\",\"value\":120.25}]");
        var receivedAt = new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc);
        var changes = new List<ValueChange<float>>();
        relay.OnCurrentChangeAsync += change => { changes.Add(change); return Task.CompletedTask; };

        // Act
        MessageReception.Run(receivedAt, () => relay.ParseData(data));

        // Assert
        changes.Should().Equal(new ValueChange<float>(120.25f, GetMiSpecValue<float>(data), receivedAt));
        relay.Current.Should().Be(GetMiSpecValue<float>(data));
    }

    [Fact]
    public void Check_Channel1PowerOn_Works()
    {
        // Arrange
        var did = _fixture.Create<string>();
        var cmd = $"{{\"cmd\":\"write\",\"did\":\"{did}\",\"params\":[{{\"res_name\":\"4.1.85\",\"value\":1}}]}}";
        var relay = CreateRelay(did);

        // Act
        relay.Channel1PowerOnAsync();

        // Assert
        _mqttTransport.Verify(x => x.SendMessageAsync(cmd, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void Check_Channel2PowerOn_Works()
    {
        // Arrange
        var did = _fixture.Create<string>();
        var cmd = $"{{\"cmd\":\"write\",\"did\":\"{did}\",\"params\":[{{\"res_name\":\"4.2.85\",\"value\":1}}]}}";
        var relay = CreateRelay(did);

        // Act
        relay.Channel2PowerOnAsync();

        // Assert
        _mqttTransport.Verify(x => x.SendMessageAsync(cmd, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(AqaraDualWirelessRelayCN.ChannelState.Off, 1)]
    [InlineData(AqaraDualWirelessRelayCN.ChannelState.On, 0)]
    public void Check_Channel1ToggleState_Works(AqaraDualWirelessRelayCN.ChannelState state, int value)
    {
        // Arrange
        var did = _fixture.Create<string>();
        var cmd = $"{{\"cmd\":\"write\",\"did\":\"{did}\",\"params\":[{{\"res_name\":\"4.1.85\",\"value\":{value}}}]}}";
        var relay = CreateRelay(did);
        relay.ParseData(System.Text.Json.JsonSerializer.Serialize(new[] { new { res_name = "4.1.85", value = (int)(state) } }));

        // Act
        relay.Channel1ToggleStateAsync();

        // Assert
        _mqttTransport.Verify(x => x.SendMessageAsync(cmd, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(AqaraDualWirelessRelayCN.ChannelState.Off, 1)]
    [InlineData(AqaraDualWirelessRelayCN.ChannelState.On, 0)]
    public void Check_Channel2ToggleState_Works(AqaraDualWirelessRelayCN.ChannelState state, int value)
    {
        // Arrange
        var did = _fixture.Create<string>();
        var cmd = $"{{\"cmd\":\"write\",\"did\":\"{did}\",\"params\":[{{\"res_name\":\"4.2.85\",\"value\":{value}}}]}}";
        var relay = CreateRelay(did);
        relay.ParseData(System.Text.Json.JsonSerializer.Serialize(new[] { new { res_name = "4.2.85", value = (int)(state) } }));

        // Act
        relay.Channel2ToggleStateAsync();

        // Assert
        _mqttTransport.Verify(x => x.SendMessageAsync(cmd, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(AqaraDualWirelessRelayCN.PowerMemoryState.PowerOff, 0)]
    [InlineData(AqaraDualWirelessRelayCN.PowerMemoryState.Previous, 1)]
    public void Check_SetPowerMemoryState_Works(AqaraDualWirelessRelayCN.PowerMemoryState state, int value)
    {
        // Arrange
        var did = _fixture.Create<string>();
        var cmd = $"{{\"cmd\":\"write\",\"did\":\"{did}\",\"params\":[{{\"res_name\":\"8.0.2030\",\"value\":{value}}}]}}";
        var relay = CreateRelay(did);

        // Act
        relay.SetPowerMemoryStateAsync(state);

        // Assert
        _mqttTransport.Verify(x => x.SendMessageAsync(cmd, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(AqaraDualWirelessRelayCN.InterlockState.Disabled, 0)]
    [InlineData(AqaraDualWirelessRelayCN.InterlockState.Enabled, 1)]
    public void Check_SetInterlock_Works(AqaraDualWirelessRelayCN.InterlockState state, int value)
    {
        // Arrange
        var did = _fixture.Create<string>();
        var cmd = $"{{\"cmd\":\"write\",\"did\":\"{did}\",\"params\":[{{\"res_name\":\"4.9.85\",\"value\":{value}}}]}}";
        var relay = CreateRelay(did);

        // Act
        relay.SetInterlockAsync(state);

        // Assert
        _mqttTransport.Verify(x => x.SendMessageAsync(cmd, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(1, AqaraDualWirelessRelayCN.InterlockState.Enabled)]
    [InlineData(0, AqaraDualWirelessRelayCN.InterlockState.Disabled)]
    [InlineData(7, AqaraDualWirelessRelayCN.InterlockState.Unknown)]
    public void Interlock_Report_Updates_State(int value, AqaraDualWirelessRelayCN.InterlockState expected)
    {
        var relay = CreateRelay(_fixture.Create<string>());

        relay.ParseData($"[{{\"res_name\":\"4.9.85\",\"value\":{value}}}]");

        relay.Interlock.Should().Be(expected);
    }
    [Fact]
    public async Task Check_Channel1PowerOn_Works_Async()
    {
        // Arrange
        var did = _fixture.Create<string>();
        var cmd = $"{{\"cmd\":\"write\",\"did\":\"{did}\",\"params\":[{{\"res_name\":\"4.1.85\",\"value\":1}}]}}";
        var relay = CreateRelay(did);

        // Act
        await relay.Channel1PowerOnAsync();

        // Assert
        _mqttTransport.Verify(x => x.SendMessageAsync(cmd, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Toggling_Unknown_Channel_Switches_It_On(int channel)
    {
        using var relay = CreateRelay("unknown-relay");
        Assert.Equal(AqaraDualWirelessRelayCN.ChannelState.Unknown, channel == 1 ? relay.Channel1 : relay.Channel2);
        if (channel == 1) await relay.Channel1ToggleStateAsync();
        else await relay.Channel2ToggleStateAsync();

        var expected = $"{{\"cmd\":\"write\",\"did\":\"unknown-relay\",\"params\":[{{\"res_name\":\"4.{channel}.85\",\"value\":1}}]}}";
        _mqttTransport.Verify(x => x.SendMessageAsync(expected, It.IsAny<CancellationToken>()), Times.Once);
    }

}
