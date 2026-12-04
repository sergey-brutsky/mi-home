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

public class AqaraVibrationSensorTests : MqttDeviceTestBase
{
    private AqaraVibrationSensor CreateSensor()
    {
        var sensor = CreateLumiProtocolDevice<AqaraVibrationSensor>(AqaraVibrationSensor.LUMI_MQTT_MODEL);
        ((IProtocolMappedManageableDevice)sensor).SetMqttTransport(_mqttTransport.Object);
        return sensor;
    }

    [Theory]
    [InlineData(1, "vibration")]
    [InlineData(2, "tilt")]
    [InlineData(3, "free_fall")]
    public void Status_Raises_Matching_Event(int value, string expected)
    {
        var sensor = CreateSensor();
        var raised = new List<string>();
        sensor.OnVibrationAsync += () => { raised.Add("vibration"); return Task.CompletedTask; };
        sensor.OnTiltAsync += () => { raised.Add("tilt"); return Task.CompletedTask; };
        sensor.OnFreeFallAsync += () => { raised.Add("free_fall"); return Task.CompletedTask; };

        sensor.ParseData($"[{{\"res_name\":\"13.1.85\",\"value\":{value}}}]");

        raised.Should().Equal(expected);
    }

    [Fact]
    public void Tilt_Angle_And_Bed_Activity_Pass_Old_Values()
    {
        var sensor = CreateSensor();
        sensor.ParseData("[{\"res_name\":\"0.2.85\",\"value\":30},{\"res_name\":\"0.1.85\",\"value\":10}]");
        ValueChange<int>? angle = null;
        ValueChange<int>? activity = null;
        sensor.OnFinalTiltAngleAsync += x => { angle = x; return Task.CompletedTask; };
        sensor.OnBedActivityAsync += x => { activity = x; return Task.CompletedTask; };
        var receivedAt = new DateTime(2026, 11, 28, 12, 34, 56, DateTimeKind.Utc);

        MessageReception.Run(receivedAt, () => sensor.ParseData(
            "[{\"res_name\":\"0.2.85\",\"value\":120},{\"res_name\":\"0.1.85\",\"value\":200}]"));

        sensor.FinalTiltAngle.Should().Be(120);
        sensor.BedActivity.Should().Be(200);
        angle.Should().NotBeNull();
        angle.Value.Previous.Should().Be(30);
        angle.Value.Current.Should().Be(120);
        angle.Value.TimestampUtc.Should().Be(receivedAt);
        activity.Should().NotBeNull();
        activity.Value.Previous.Should().Be(10);
        activity.Value.Current.Should().Be(200);
        activity.Value.TimestampUtc.Should().Be(receivedAt);
    }

    [Fact]
    public void Initial_Properties_Are_Battery_Device_Ones()
    {
        var sensor = CreateSensor();
        sensor.GetInitialPropertyNames().Should().Equal("voltage", "battery", "lqi", "chip_temperature");

        sensor.SetInitialProperties([JsonValue.Create(3005), JsonValue.Create(95), JsonValue.Create(120), JsonValue.Create(25)]);

        sensor.Voltage.Should().Be(3.005f);
        sensor.BatteryPercent.Should().Be(95);
    }

    [Theory]
    [InlineData(AqaraVibrationSensor.SensitivityState.Low, 21)]
    [InlineData(AqaraVibrationSensor.SensitivityState.Middle, 11)]
    [InlineData(AqaraVibrationSensor.SensitivityState.High, 1)]
    public void SetSensitivity_Sends_Write_Command(AqaraVibrationSensor.SensitivityState state, int value)
    {
        var sensor = CreateSensor();

        sensor.SetSensitivityAsync(state);

        _mqttTransport.Verify(x => x.SendMessageAsync(
            $"{{\"cmd\":\"write\",\"did\":\"{sensor.DeviceId}\",\"params\":[{{\"res_name\":\"14.1.85\",\"value\":{value}}}]}}", It.IsAny<CancellationToken>()), Times.Once);
    }
    [Theory]
    [InlineData(AqaraVibrationSensor.SensitivityState.Low, 21)]
    [InlineData(AqaraVibrationSensor.SensitivityState.Middle, 11)]
    [InlineData(AqaraVibrationSensor.SensitivityState.High, 1)]
    public async Task SetSensitivity_Sends_Write_Command_Async(AqaraVibrationSensor.SensitivityState state, int value)
    {
        var sensor = CreateSensor();

        await sensor.SetSensitivityAsync(state);

        _mqttTransport.Verify(x => x.SendMessageAsync(
            $"{{\"cmd\":\"write\",\"did\":\"{sensor.DeviceId}\",\"params\":[{{\"res_name\":\"14.1.85\",\"value\":{value}}}]}}", It.IsAny<CancellationToken>()), Times.Once);
    }
}
