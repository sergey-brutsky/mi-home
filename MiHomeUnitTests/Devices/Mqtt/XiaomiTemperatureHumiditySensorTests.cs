using System;
using MiHomeUnitTests.Infrastructure;
using Xunit;
using FluentAssertions;
using System.Threading.Tasks;
using MiHomeLib.Devices;
using MiHomeLib.Helpers;

namespace MiHomeUnitTests.Devices.Mqtt;

/// <summary>
/// Value change events pass the previous value, the new one is already in the property
/// </summary>
public class XiaomiTemperatureHumiditySensorTests: ProtocolDeviceTestBase
{
    private XiaomiTemperatureHumiditySensor CreateSensor() =>
        CreateLumiProtocolDevice<XiaomiTemperatureHumiditySensor>(XiaomiTemperatureHumiditySensor.LUMI_MQTT_MODEL);

    [Fact]
    public void Check_OnTemperatureChange_Event()
    {
        // Arrange
        var th = CreateSensor();
        th.ParseData("[{\"res_name\":\"0.1.85\",\"value\":2430}]");

        var changes = new ValueChangeRecorder<float>(() => th.Temperature);
        th.OnTemperatureChangeAsync += changes.Handle;
        var receivedAt = new DateTime(2026, 11, 28, 12, 34, 56, DateTimeKind.Utc);

        // Act
        MessageReception.Run(receivedAt, () => th.ParseData("[{\"res_name\":\"0.1.85\",\"value\":2515}]"));

        // Assert
        changes.Changes.Should().Equal((24.3f, 25.15f));
        changes.Received.Should().ContainSingle();
        changes.Received[0].Previous.Should().Be(24.3f);
        changes.Received[0].Current.Should().Be(25.15f);
        changes.Received[0].TimestampUtc.Should().Be(receivedAt);
    }

    [Fact]
    public void Check_OnHumidityChange_Event()
    {
        // Arrange
        var th = CreateSensor();
        th.ParseData("[{\"res_name\":\"0.2.85\",\"value\":5010}]");

        var changes = new ValueChangeRecorder<float>(() => th.Humidity);
        th.OnHumidityChangeAsync += changes.Handle;
        var receivedAt = new DateTime(2026, 11, 28, 12, 34, 56, DateTimeKind.Utc);

        // Act
        MessageReception.Run(receivedAt, () => th.ParseData("[{\"res_name\":\"0.2.85\",\"value\":4343}]"));

        // Assert
        changes.Changes.Should().Equal((50.1f, 43.43f));
        changes.Received.Should().ContainSingle();
        changes.Received[0].Previous.Should().Be(50.1f);
        changes.Received[0].Current.Should().Be(43.43f);
        changes.Received[0].TimestampUtc.Should().Be(receivedAt);
    }
}
