using MiHomeUnitTests.Devices.Mqtt;
using MiHomeUnitTests.Helpers;
using Xunit;
using Moq;
using FluentAssertions;
using MiHomeLib.MqttGateway;
using System;
using System.Threading.Tasks;

namespace MiHomeUnitTests.Gateways.Mqtt;

// Created without its own logger factory, so it reads the process-wide default changed by LoggingTests
[Collection(nameof(LoggingTests))]
public class XiaomiMultimodeGateway2BaseTests : MqttDeviceTestBase
{
    private const string GW_DID = "397569381";
    private readonly Mock<MultimodeGateway2Base> _gw;

    public XiaomiMultimodeGateway2BaseTests()
    {
        _gw = new Mock<MultimodeGateway2Base>(GW_DID, _miioTransport.Object, _mqttTransport.Object, _devicesDiscoverer.Object)
        {
            // GetInfoAsync is virtual, so the base implementation has to run for the explicit initialization below.
            CallBase = true
        };

        // 4.0 defers the miIO.info request: the constructor no longer performs it.
        // The tests were written for 3.x, where that request took id 1, so ask for the information explicitly.
        _gw.Object.GetInfoAsync().GetAwaiter().GetResult();
    }

    [Fact]
    public async Task Get_AccessMode_Returns_Correct_Network_Mode()
    {
        // Arrange
        var expected = MultimodeGateway2Base.AccessModeValue.Wireless2G;

        SetupGetProperties((2, 1, GW_DID, expected));

        // Act
        var accessMode = await _gw.Object.GetAccessModeAsync();

        // Assert
        VerifyGetProperties(2, 1, GW_DID);
        accessMode.Should().Be(expected);
    }

    [Fact]
    public async Task Set_AccessMode_Should_Setup_Correct_Access_Mode()
    {
        // Arrange
        var expected = MultimodeGateway2Base.AccessModeValue.Wireless5G;
        SetupSetProperties();

        // Act
        await _gw.Object.SetAccessModeAsync(expected);

        // Assert
        VerifySetProperties(2, 1, GW_DID, (int)expected, 2);
    }

    [Fact]
    public async Task Get_DoNotDisturbModeEnabled_Returns_Correct_DoNotDisturbMode_Mode()
    {
        // Arrange
        SetupGetProperties((6, 1, GW_DID, 0));

        // Act
        var enabled = await _gw.Object.GetDoNotDisturbModeEnabledAsync();

        // Assert
        VerifyGetProperties(6, 1, GW_DID);
        enabled.Should().BeFalse();
    }

    [Fact]
    public async Task Set_DoNotDisturbModeEnabled_Should_Setup_Correct_DoNotDisturb_Mode()
    {
        // Arrange
        var expected = 1;
        SetupSetProperties();

        // Act
        await _gw.Object.SetDoNotDisturbModeEnabledAsync(true);

        // Assert
        VerifySetProperties(6, 1, GW_DID, expected, 2);
    }

    [Fact]
    public async Task Get_DoNotDisturbEffectiveTime_Returns_Correct_DoNotDisturbEffectiveTime()
    {
        // Arrange
        var (expectedStartHour, exectedStartMinute, expectedEndHour, expectedEndMinute) = ((ushort)23, (ushort)05, (ushort)08, (ushort)10);
        var str = $"{expectedStartHour:D2}:{exectedStartMinute:D2}-{expectedEndHour:D2}:{expectedEndMinute:D2}";

        SetupGetProperties((6, 2, GW_DID, str));

        // Act
        var (startHour, startMinute, endHour, endMinute) = await _gw.Object.GetDoNotDisturbEffectiveTimeAsync();

        // Assert
        VerifyGetProperties(6, 2, GW_DID);
        startHour.Should().Be(expectedStartHour);
        startMinute.Should().Be(exectedStartMinute);
        endHour.Should().Be(expectedEndHour);
        endMinute.Should().Be(expectedEndMinute);
    }

    [Fact]
    public async Task Set_Correct_DoNotDisturb_EffectiveTime_Should_Work_As_Expected()
    {
        // Arrange
        var (expectedStartHour, exectedStartMinute, expectedEndHour, expectedEndMinute) = ((ushort)23, (ushort)05, (ushort)08, (ushort)10);
        var expected = $"{expectedStartHour:D2}:{exectedStartMinute:D2}-{expectedEndHour:D2}:{expectedEndMinute:D2}"; ;
        SetupSetProperties();

        // Act
        await _gw.Object.SetDoNotDisturbEffectiveTimeAsync((expectedStartHour, exectedStartMinute, expectedEndHour, expectedEndMinute));

        // Assert
        VerifySetProperties(6, 2, GW_DID, expected, 2);
    }

    [Theory]
    [InlineData(25, 05, 08, 10)]
    [InlineData(23, 60, 08, 10)]
    [InlineData(23, 05, 30, 10)]
    [InlineData(23, 05, 08, 65)]
    public async Task Set_InCorrect_EffectiveTime_Should_Throw_Exception(ushort startHour, ushort startMinute, ushort endHour, ushort endMinute)
    {
        // Act
        await _gw
            .Object
            .Awaiting(x => x.SetDoNotDisturbEffectiveTimeAsync((startHour, startMinute, endHour, endMinute)))
            .Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task Get_Led_Brightness_Should_Return_Correct_Brightness_Value()
    {
        // Arrange
        ushort expected = 55;

        SetupGetProperties((6, 3, GW_DID, expected));

        // Act
        var ledBrightness = await _gw.Object.GetLedIndicatorBrightnessAsync();

        // Assert
        VerifyGetProperties(6, 3, GW_DID);
        ledBrightness.Should().Be(expected);
    }

    [Fact]
    public async Task Set_Correct_Led_Brightness_Should_Work_As_Expected()
    {
        // Arrange
        ushort expected = 60;
        SetupSetProperties();

        // Act
        await _gw.Object.SetLedIndicatorBrightnessAsync(expected);

        // Assert
        VerifySetProperties(6, 3, GW_DID, expected, 2);
    }

    [Fact]
    public async Task Set_Incorrect_Led_Brightness_Should_Throw_Exceptions()
    {
        // Act
        await _gw
            .Object
            .Awaiting(x => x.SetLedIndicatorBrightnessAsync(150))
            .Should().ThrowAsync<ArgumentOutOfRangeException>();
    }
    
    [Fact]
    public async Task Get_AccidentalDeletionEnabled_Should_Return_Correct_Value()
    {
        // Arrange
        SetupGetProperties((7, 1, GW_DID, 1));

        // Act
        var accidentalDeletion = await _gw.Object.GetAccidentalDeletionEnabledAsync();

        // Assert
        VerifyGetProperties(7, 1, GW_DID);
        accidentalDeletion.Should().BeTrue();
    }

    [Fact]
    public async Task Set_Accidental_Deletion_Should_Work_As_Expected()
    {
        // Arrange
        var expected = 0;
        SetupSetProperties();

        // Act
        await _gw.Object.SetAccidentalDeletionEnabledAsync(false);

        // Assert
        VerifySetProperties(7, 1, GW_DID, expected, 2);
    }
}
