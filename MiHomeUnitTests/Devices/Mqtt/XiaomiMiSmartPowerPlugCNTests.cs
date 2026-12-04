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

namespace MiHomeUnitTests.Devices.Mqtt;

public class XiaomiMiSmartPowerPlugCNTests : MqttDeviceTestBase
{
    [Fact]
    public async Task Confirmed_Power_Waits_For_Transport_Acknowledgement()
    {
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var commands = _mqttTransport.As<MiHomeLib.MqttGateway.IMqttCommandTransport>();
        var plug = CreatePlug();
        commands.Setup(x => x.SendCommandAsync(It.Is<string>(message =>
            message.Contains(plug.DeviceId) && message.Contains("4.1.85")), It.IsAny<System.Threading.CancellationToken>()))
            .Returns(completion.Task);
        var pending = plug.SetStateConfirmedAsync(XiaomiMiSmartPowerPlugCN.PlugState.On);
        pending.IsCompleted.Should().BeFalse();
        completion.SetResult(true);
        await pending;
        commands.Verify(x => x.SendCommandAsync(It.IsAny<string>(), It.IsAny<System.Threading.CancellationToken>()), Times.Once);
    }

    [Fact]
    public void Confirmed_Power_Requires_Transport_Support_And_Valid_State()
    {
        var plug = CreatePlug();
        System.Action unsupported = () => plug.SetStateConfirmedAsync(XiaomiMiSmartPowerPlugCN.PlugState.On);
        unsupported.Should().Throw<System.NotSupportedException>();
        System.Action invalid = () => plug.SetStateConfirmedAsync((XiaomiMiSmartPowerPlugCN.PlugState)99);
        invalid.Should().Throw<System.ArgumentOutOfRangeException>();
    }

    private XiaomiMiSmartPowerPlugCN CreatePlug()
    {
        var plug = CreateLumiProtocolDevice<XiaomiMiSmartPowerPlugCN>(XiaomiMiSmartPowerPlugCN.LUMI_MQTT_MODEL);
        ((IProtocolMappedManageableDevice)plug).SetMqttTransport(_mqttTransport.Object);
        return plug;
    }

    private string WriteCommand(string did, string resource, int value) =>
        $"{{\"cmd\":\"write\",\"did\":\"{did}\",\"params\":[{{\"res_name\":\"{resource}\",\"value\":{value}}}]}}";

    [Fact]
    public void Initial_Properties_Are_Read_In_Order()
    {
        var plug = CreatePlug();
        plug.GetInitialPropertyNames().Should().Equal("neutral_0", "load_power", "max_power", "lqi", "chip_temperature");

        plug.SetInitialProperties([JsonValue.Create("on"), JsonValue.Create(12.5f), JsonValue.Create(1800), JsonValue.Create(132), JsonValue.Create(35)]);

        plug.State.Should().Be(XiaomiMiSmartPowerPlugCN.PlugState.On);
        plug.LoadPower.Should().Be(12.5f);
        plug.MaxPower.Should().Be(1800);
        plug.LinkQuality.Should().Be(132);
        plug.ChipTemperature.Should().Be(35);
    }

    [Fact]
    public void Initial_Off_Is_Known_Without_A_State_Change_Event()
    {
        using var plug = CreatePlug();
        var changes = 0;
        plug.OnStateChangeAsync += _ => { changes++; return Task.CompletedTask; };

        plug.State.Should().Be(XiaomiMiSmartPowerPlugCN.PlugState.Off);
        plug.HasKnownState.Should().BeFalse();
        plug.SetInitialProperty("neutral_0", JsonValue.Create("unknown"));
        plug.HasKnownState.Should().BeFalse();

        plug.SetInitialProperty("neutral_0", JsonValue.Create("off"));

        plug.HasKnownState.Should().BeTrue();
        plug.State.Should().Be(XiaomiMiSmartPowerPlugCN.PlugState.Off);
        changes.Should().Be(0);
    }

    [Fact]
    public void Check_OnStateChange_Event_Only_On_Real_Change()
    {
        var plug = CreatePlug();
        var changes = new List<ValueChange<XiaomiMiSmartPowerPlugCN.PlugState>>();
        plug.OnStateChangeAsync += change => { changes.Add(change); return Task.CompletedTask; };
        var receivedAt = new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc);

        MessageReception.Run(receivedAt, () => plug.ParseData("[{\"res_name\":\"4.1.85\",\"value\":1}]"));
        plug.ParseData("[{\"res_name\":\"4.1.85\",\"value\":1}]");

        changes.Should().Equal(new ValueChange<XiaomiMiSmartPowerPlugCN.PlugState>(
            XiaomiMiSmartPowerPlugCN.PlugState.Off, XiaomiMiSmartPowerPlugCN.PlugState.On, receivedAt));
        plug.State.Should().Be(XiaomiMiSmartPowerPlugCN.PlugState.On);
    }

    [Fact]
    public void Check_OnLoadPowerChange_Event_Passes_Old_Value()
    {
        var plug = CreatePlug();
        plug.ParseData("[{\"res_name\":\"0.12.85\",\"value\":10}]");
        var changes = new List<ValueChange<float>>();
        plug.OnLoadPowerChangeAsync += x => { changes.Add(x); return Task.CompletedTask; };
        var receivedAt = new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc);

        MessageReception.Run(receivedAt, () => plug.ParseData("[{\"res_name\":\"0.12.85\",\"value\":42.2}]"));

        plug.LoadPower.Should().Be(42.2f);
        changes.Should().Equal(new ValueChange<float>(10f, 42.2f, receivedAt));
    }

    [Fact]
    public void Check_PowerOn_And_PowerOff_Work()
    {
        var plug = CreatePlug();

        plug.PowerOnAsync();
        plug.PowerOffAsync();

        _mqttTransport.Verify(x => x.SendMessageAsync(WriteCommand(plug.DeviceId, "4.1.85", 1), It.IsAny<CancellationToken>()), Times.Once);
        _mqttTransport.Verify(x => x.SendMessageAsync(WriteCommand(plug.DeviceId, "4.1.85", 0), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(XiaomiMiSmartPowerPlugCN.PlugState.Off, 1)]
    [InlineData(XiaomiMiSmartPowerPlugCN.PlugState.On, 0)]
    public void Check_Toggle_Works(XiaomiMiSmartPowerPlugCN.PlugState state, int value)
    {
        var plug = CreatePlug();
        plug.ParseData($"[{{\"res_name\":\"4.1.85\",\"value\":{(int)state}}}]");

        plug.ToggleStateAsync();

        _mqttTransport.Verify(x => x.SendMessageAsync(WriteCommand(plug.DeviceId, "4.1.85", value), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void Check_Settings_Commands_Work()
    {
        var plug = CreatePlug();

        plug.SetPowerMemoryStateAsync(XiaomiMiSmartPowerPlugCN.PowerMemoryState.Previous);
        plug.SetChargeProtectionAsync(XiaomiMiSmartPowerPlugCN.ChargeProtect.On);
        plug.SetLedStateAsync(XiaomiMiSmartPowerPlugCN.LedState.TurnOffAtNightTime);

        _mqttTransport.Verify(x => x.SendMessageAsync(WriteCommand(plug.DeviceId, "8.0.2030", 1), It.IsAny<CancellationToken>()), Times.Once);
        _mqttTransport.Verify(x => x.SendMessageAsync(WriteCommand(plug.DeviceId, "8.0.2031", 1), It.IsAny<CancellationToken>()), Times.Once);
        _mqttTransport.Verify(x => x.SendMessageAsync(WriteCommand(plug.DeviceId, "8.0.2032", 0), It.IsAny<CancellationToken>()), Times.Once);
    }
    [Fact]
    public async Task Check_PowerOn_And_PowerOff_Work_Async()
    {
        var plug = CreatePlug();

        await plug.PowerOnAsync();
        await plug.PowerOffAsync();

        _mqttTransport.Verify(x => x.SendMessageAsync(WriteCommand(plug.DeviceId, "4.1.85", 1), It.IsAny<CancellationToken>()), Times.Once);
        _mqttTransport.Verify(x => x.SendMessageAsync(WriteCommand(plug.DeviceId, "4.1.85", 0), It.IsAny<CancellationToken>()), Times.Once);
    }
}
