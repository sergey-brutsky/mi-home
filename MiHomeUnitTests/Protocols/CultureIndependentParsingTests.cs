using System;
using System.Globalization;
using FluentAssertions;
using MiHomeLib.Devices;
using MiHomeLib.Protocols;
using MiHomeUnitTests.Infrastructure;
using Xunit;

namespace MiHomeUnitTests.Protocols;

/// <summary>
/// Some cultures write the negative sign with an invisible direction mark and do not parse "-250".
/// </summary>
public sealed class CultureIndependentParsingTests : IDisposable
{
    private readonly CultureInfo _previous = CultureInfo.CurrentCulture;
    private readonly ErrorRecordingLoggerFactory _loggerFactory = new();

    [Theory]
    [InlineData("en-US")]
    [InlineData("sv-SE")]
    [InlineData("he-IL")]
    [InlineData("ar-SA")]
    [InlineData("fa-IR")]
    public void Negative_Gateway2_Temperature_Is_Read_In_Any_Culture(string culture)
    {
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        using var xiaomi = new XiaomiTemperatureHumiditySensor("xiaomi", 0, _loggerFactory);
        using var aqara = new AqaraTemperatureHumiditySensor("aqara", 0, _loggerFactory);
        xiaomi.InitializeProtocol(DeviceProtocol.XiaomiGateway2);
        aqara.InitializeProtocol(DeviceProtocol.XiaomiGateway2);

        xiaomi.ParseData("""{"temperature":"-250","humidity":"4100"}""");
        aqara.ParseData("""{"temperature":"-1250","humidity":"4200","pressure":"9990"}""");

        xiaomi.Temperature.Should().Be(-2.5f);
        xiaomi.Humidity.Should().Be(41f);
        aqara.Temperature.Should().Be(-12.5f);
        aqara.Humidity.Should().Be(42f);
        aqara.Pressure.Should().Be(999f);
        _loggerFactory.Entries.Should().BeEmpty();
    }

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _previous;
        _loggerFactory.Dispose();
    }
}
