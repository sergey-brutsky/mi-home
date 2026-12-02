using MiHomeLib.Protocols;
using System.Collections.Generic;
using System.Threading.Tasks;
using FluentAssertions;
using System;
using MiHomeLib;
using MiHomeLib.Devices;
using MiHomeLib.Helpers;
using MiHomeLib.XiaomiGateway2;
using Xunit;
using UnifiedTemperatureHumiditySensor = MiHomeLib.Devices.XiaomiTemperatureHumiditySensor;

namespace MiHomeUnitTests.Devices.Gateway2;

public class XiaomiTemperatureHumiditySensorTests: Gateway2DeviceTestBase
{
    private readonly string _sid = "158d000156a94b";
    private readonly int _shortId = 12345;

    private readonly UnifiedTemperatureHumiditySensor _thSensor;

    public XiaomiTemperatureHumiditySensorTests()
    {
        ProtocolDeviceRegistry.TryCreate(
            DeviceProtocol.XiaomiGateway2,
            UnifiedTemperatureHumiditySensor.XIAOMI_GATEWAY2_MODEL,
            _sid,
            _shortId,
            _loggerFactory,
            out var device).Should().BeTrue();
        _thSensor = (UnifiedTemperatureHumiditySensor)device;
    }

    [Fact]
    public void Check_ThSensor_Raised_Temperature_And_Humdity_Change()
    {
        // Arrange: the sensor already knows its previous values
        HandleHeartbeat(2995, "1550", "7000");

        ValueChange<float>? temperatureChange = null;
        ValueChange<float>? humidityChange = null;

        _thSensor.OnTemperatureChangeAsync += (change) =>
        {
            temperatureChange = change;
            _thSensor.Temperature.Should().Be(16.01f, "the property already holds the new value");
            return Task.CompletedTask;
        };

        _thSensor.OnHumidityChangeAsync += (change) =>
        {
            humidityChange = change;
            _thSensor.Humidity.Should().Be(72.14f, "the property already holds the new value");
            return Task.CompletedTask;
        };

        // Act
        var receivedAt = new DateTime(2026, 11, 28, 12, 34, 56, DateTimeKind.Utc);
        MessageReception.Run(receivedAt, () => HandleHeartbeat(2995, "1601", "7214"));

        // Assert: change events pass the previous value, the new one and the reception time
        temperatureChange.Should().NotBeNull();
        temperatureChange.Value.Previous.Should().Be(15.5f);
        temperatureChange.Value.Current.Should().Be(16.01f);
        temperatureChange.Value.TimestampUtc.Should().Be(receivedAt);
        humidityChange.Should().NotBeNull();
        humidityChange.Value.Previous.Should().Be(70f);
        humidityChange.Value.Current.Should().Be(72.14f);
        humidityChange.Value.TimestampUtc.Should().Be(receivedAt);
    }

    private void HandleHeartbeat(int voltage, string temperature, string humidity)
    {
        var cmd = CreateCommand("heartbeat", UnifiedTemperatureHumiditySensor.XIAOMI_GATEWAY2_MODEL, _sid, _shortId,
                new Dictionary<string, object>
                {
                    { "voltage", voltage },
                    { "temperature", temperature },
                    { "humidity", humidity },
                });

        _thSensor.ParseData(Gateway2Message.Parse(cmd).Data);
    }

    [Fact]
    public void Check_ThSensor_Humidity_Report_Data()
    {
        // Arrange
        var cmd = CreateCommand("report", UnifiedTemperatureHumiditySensor.XIAOMI_GATEWAY2_MODEL, _sid, _shortId,
                new Dictionary<string, object>
                {
                    { "humidity", "7159" }
                });

        // Act
        _thSensor.ParseData(Gateway2Message.Parse(cmd).Data);

        // Assert
        Assert.Equal(_sid, _thSensor.DeviceId);
        Assert.Equal(71.59f, _thSensor.Humidity);
    }

    [Fact]
    public void Check_ThSensor_Temperature_Report_Data()
    {
        // Arrange
        var cmd = CreateCommand("report", UnifiedTemperatureHumiditySensor.XIAOMI_GATEWAY2_MODEL, _sid, _shortId,
                new Dictionary<string, object>
                {
                    { "temperature", "1602" }
                });

        // Act
        _thSensor.ParseData(Gateway2Message.Parse(cmd).Data);

        // Assert
        Assert.Equal(_sid, _thSensor.DeviceId);
        Assert.Equal(16.02f, _thSensor.Temperature);
    }

    [Fact]
    public void Check_ThSensor_Hearbeat_Data()
    {
        // Arrange
        var cmd = CreateCommand("heartbeat", UnifiedTemperatureHumiditySensor.XIAOMI_GATEWAY2_MODEL, _sid, _shortId,
                new Dictionary<string, object>
                {
                    { "voltage", 2995 },
                    { "temperature", "1601" },
                    { "humidity", "7214" },
                });

        // Act
        _thSensor.ParseData(Gateway2Message.Parse(cmd).Data);

        // Assert
        Assert.Equal(_sid, _thSensor.DeviceId);
        Assert.Equal(2.995f, _thSensor.Voltage);
        Assert.Equal(16.01f, _thSensor.Temperature);
        Assert.Equal(72.14f, _thSensor.Humidity);
        _thSensor.ToString().Should().Contain("Voltage:")
            .And.NotContain("BatteryPercent:")
            .And.NotContain("LinkQuality:")
            .And.NotContain("ChipTemperature:");
    }
}
