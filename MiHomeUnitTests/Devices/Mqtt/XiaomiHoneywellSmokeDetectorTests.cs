using System.Threading;
using MiHomeLib.Protocols;
using System;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using FluentAssertions;
using MiHomeLib;
using MiHomeLib.Devices;
using MiHomeLib.Helpers;
using Moq;
using Xunit;

namespace MiHomeUnitTests.Devices.Mqtt;

public class XiaomiHoneywellSmokeDetectorTests: MqttDeviceTestBase
{
    private XiaomiHoneywellSmokeDetector CreateSensor(bool withTransport = true)
    {
        var sensor = CreateLumiProtocolDevice<XiaomiHoneywellSmokeDetector>(XiaomiHoneywellSmokeDetector.LUMI_MQTT_MODEL);
        if (withTransport)
            ((IProtocolMappedManageableDevice)sensor).SetMqttTransport(_mqttTransport.Object);
        return sensor;
    }

    [Fact]
    public void Initial_Properties_Are_Density_Lqi_And_Chip_Temperature()
    {
        var sensor = CreateSensor();
        sensor.GetInitialPropertyNames().Should().Equal("density", "lqi", "chip_temperature");

        sensor.SetInitialProperties([JsonValue.Create(3), JsonValue.Create(150), JsonValue.Create(30)]);

        sensor.SmokeDensity.Should().Be(3);
        sensor.LinkQuality.Should().Be(150);
        sensor.ChipTemperature.Should().Be(30);
    }

    [Fact]
    public void Check_OnSmokeDensityChange_Event_Passes_Old_Value()
    {
        var sensor = CreateSensor();
        sensor.ParseData("[{\"res_name\":\"0.1.85\",\"value\":2}]");
        var changes = new System.Collections.Generic.List<ValueChange<int>>();
        sensor.OnSmokeDensityChangeAsync += x => { changes.Add(x); sensor.SmokeDensity.Should().Be(15); return Task.CompletedTask; };
        var receivedAt = new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc);

        MessageReception.Run(receivedAt, () => sensor.ParseData("[{\"res_name\":\"0.1.85\",\"value\":15}]"));

        changes.Should().Equal(new ValueChange<int>(2, 15, receivedAt));
    }

    [Theory]
    [InlineData(1, true, "alarm")]
    [InlineData(0, false, "stopped")]
    public void Smoke_Report_Raises_Alarm_Events(int value, bool expectedAlarm, string expectedEvent)
    {
        var sensor = CreateSensor();
        string raised = null;
        sensor.OnAlarmAsync += () => { raised = "alarm"; return Task.CompletedTask; };
        sensor.OnAlarmStoppedAsync += () => { raised = "stopped"; return Task.CompletedTask; };

        sensor.ParseData($"[{{\"res_name\":\"13.1.85\",\"value\":{value}}}]");

        sensor.Alarm.Should().Be(expectedAlarm);
        raised.Should().Be(expectedEvent);
    }

    [Theory]
    [InlineData(67174400)]
    [InlineData(67239936)]
    [InlineData(67305472)]
    public void Check_OnSmokeSensitivityModeChanged_Event(int value)
    {
        var sensor = CreateSensor();
        XiaomiHoneywellSmokeDetector.SensitivityMode? mode = null;
        sensor.OnSmokeSensitivityModeChangedAsync += x => { mode = x; return Task.CompletedTask; };

        sensor.ParseData($"[{{\"res_name\":\"14.1.85\",\"value\":{value}}}]");

        mode.Should().Be((XiaomiHoneywellSmokeDetector.SensitivityMode)value);
    }

    [Fact]
    public void Voltage_Report_Is_Taken()
    {
        var sensor = CreateSensor();
        var changes = new System.Collections.Generic.List<ValueChange<float>>();
        sensor.OnVoltageChangeAsync += change => { changes.Add(change); return Task.CompletedTask; };
        var receivedAt = new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc);

        MessageReception.Run(receivedAt, () => sensor.ParseData("[{\"res_name\":\"8.0.2008\",\"value\":3065}]"));

        sensor.Voltage.Should().Be(3.065f);
        changes.Should().Equal(new ValueChange<float>(0, 3.065f, receivedAt));
    }

    [Theory]
    [InlineData("8.0.2007")]
    [InlineData("8.0.2006")]
    public void Diagnostics_Report_Passes_Previous_Current_And_Timestamp(string resource)
    {
        var sensor = CreateSensor();
        sensor.ParseData($"[{{\"res_name\":\"{resource}\",\"value\":35}}]");
        var changes = new System.Collections.Generic.List<ValueChange<byte>>();
        if (resource == "8.0.2007")
            sensor.OnLinkQualityChangeAsync += change => { changes.Add(change); return Task.CompletedTask; };
        else
            sensor.OnChipTemperatureChangeAsync += change => { changes.Add(change); return Task.CompletedTask; };
        var receivedAt = new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc);

        MessageReception.Run(receivedAt, () => sensor.ParseData($"[{{\"res_name\":\"{resource}\",\"value\":36}}]"));

        changes.Should().Equal(new ValueChange<byte>(35, 36, receivedAt));
    }

    [Fact]
    public async Task Check_RunSelfTest_Works()
    {
        var sensor = CreateSensor();
        var cmd = $"{{\"cmd\":\"write\",\"did\":\"{sensor.DeviceId}\",\"params\":[{{\"res_name\":\"14.1.85\",\"value\":{XiaomiHoneywellSmokeDetector.SELF_TEST_MAGIC_NUMBER}}}]}}";

        await sensor.RunSelfTestAsync();

        _mqttTransport.Verify(x => x.SendMessageAsync(cmd, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Commands_Without_Mqtt_Transport_Throw_NotSupported()
    {
        var sensor = CreateSensor(withTransport: false);

        await sensor.Awaiting(x => x.RunSelfTestAsync()).Should().ThrowAsync<NotSupportedException>().WithMessage("*Lumi MQTT gateways*");
    }
    [Theory]
    [InlineData(XiaomiHoneywellSmokeDetector.SensitivityMode.NoSmoke, 67174400)]
    [InlineData(XiaomiHoneywellSmokeDetector.SensitivityMode.LowSmoke, 67239936)]
    [InlineData(XiaomiHoneywellSmokeDetector.SensitivityMode.MiddleSmoke, 67305472)]
    public async Task Check_SetSensitivity_Works_Async(XiaomiHoneywellSmokeDetector.SensitivityMode mode, int value)
    {
        var sensor = CreateSensor();
        var cmd = $"{{\"cmd\":\"write\",\"did\":\"{sensor.DeviceId}\",\"params\":[{{\"res_name\":\"14.1.85\",\"value\":{value}}}]}}";

        await sensor.SetSensitivityAsync(mode);

        _mqttTransport.Verify(x => x.SendMessageAsync(cmd, It.IsAny<CancellationToken>()), Times.Once);
    }
}
