using System;
using System.Threading.Tasks;
using FluentAssertions;
using MiHomeLib.Devices;
using MiHomeLib.Helpers;
using Xunit;

namespace MiHomeUnitTests.Devices.Mqtt;

public class XiaomiBluetoothHygrothermograph2Tests : ProtocolDeviceTestBase
{
    [Theory]
    [InlineData("E500", 22.9f, "f100", 24.1f)]
    [InlineData("fb00", 25.1f, "dc00", 22f)]
    [InlineData("d400", 21.2f, "dc00", 22f)]
    [InlineData("cbff", -5.3f, "0a00", 1f)]
    public void Check_OnTemperatureChange_Event(string edata, float expectedTemperature, string oldData, float oldTemperature)
    {
        var sensor = CreateLumiBleProtocolDevice<XiaomiBluetoothHygrothermograph2>(XiaomiBluetoothHygrothermograph2.PDID);
        sensor.ParseData(SetupBleAsyncEventParams(4100, oldData).ToString());
        ValueChange<float>? reported = null;
        sensor.OnTemperatureChangeAsync += value =>
        {
            reported = value;
            sensor.Temperature.Should().Be(expectedTemperature);
            return Task.CompletedTask;
        };

        var receivedAt = new DateTime(2026, 11, 28, 12, 34, 56, DateTimeKind.Utc);
        MessageReception.Run(receivedAt,
            () => sensor.ParseData(SetupBleAsyncEventParams(4100, edata).ToString()));

        reported.Should().NotBeNull();
        reported.Value.Previous.Should().Be(oldTemperature);
        reported.Value.Current.Should().Be(expectedTemperature);
        reported.Value.TimestampUtc.Should().Be(receivedAt);
    }

    [Theory]
    [InlineData("E601", 48.6f, "bc01", 44.4f)]
    [InlineData("e301", 48.3f, "bc01", 44.4f)]
    [InlineData("5102", 59.3f, "bc01", 44.4f)]
    [InlineData("5202", 59.4f, "bc01", 44.4f)]
    [InlineData("5302", 59.5f, "bc01", 44.4f)]
    public void Check_OnHumidityChange_Event(string edata, float expectedHumidity, string oldData, float oldHumidity)
    {
        var sensor = CreateLumiBleProtocolDevice<XiaomiBluetoothHygrothermograph2>(XiaomiBluetoothHygrothermograph2.PDID);
        sensor.ParseData(SetupBleAsyncEventParams(4102, oldData).ToString());
        ValueChange<float>? reported = null;
        sensor.OnHumidityChangeAsync += value =>
        {
            reported = value;
            sensor.Humidity.Should().Be(expectedHumidity);
            return Task.CompletedTask;
        };

        var receivedAt = new DateTime(2026, 11, 28, 12, 34, 56, DateTimeKind.Utc);
        MessageReception.Run(receivedAt,
            () => sensor.ParseData(SetupBleAsyncEventParams(4102, edata).ToString()));

        reported.Should().NotBeNull();
        reported.Value.Previous.Should().Be(oldHumidity);
        reported.Value.Current.Should().Be(expectedHumidity);
        reported.Value.TimestampUtc.Should().Be(receivedAt);
    }
}
