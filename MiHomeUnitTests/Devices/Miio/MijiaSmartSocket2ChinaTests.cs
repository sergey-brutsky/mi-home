using MiHomeUnitTests.Infrastructure;
using Xunit;
using MiHomeLib.MiioDevices;
using Moq;
using FluentAssertions;
using MiHomeLib;
using System;
using System.Threading.Tasks;

namespace MiHomeUnitTests.Devices.Miio;

public class MijiaSmartSocket2ChinaTests : MiioDeviceTestBase
{
    private readonly MijiaSmartSocket2China _socket;

    public MijiaSmartSocket2ChinaTests()
    {
        SetupMiioInfo();

        // 4.0 defers the miIO.info request: the constructor no longer performs it.
        _socket = Initialize(new MijiaSmartSocket2China(_miioTransport.Object));
    }

    [Fact]
    public void ToString_Returns_Valid_State()
    {
        // Act
        var str = _socket.ToString();

        // Assert        
        str.Should().Contain($"Model: {MijiaSmartSocket2China.MARKET_MODEL} {MijiaSmartSocket2China.MODEL}");
    }

    [Fact]
    public async Task GetPowerState_Should_Return_Correct_Value()
    {
        // Arrange
        SetupGetProperties((2, 1, true));

        // Act
        var turnedOn = await _socket.GetPowerStateAsync();

        // Assert
        VerifyGetProperties(2, 1, "2-1");
        turnedOn.Should().BeTrue();
    }

    [Fact]
    public async Task TurnOn_Should_Work_As_Expected()
    {
        // Arrange
        SetupSetProperties();

        // Act
        await _socket.TurnOnAsync();

        // Assert
        VerifySetProperties(2, 1, true);
    }

    [Fact]
    public async Task TurnOff_Should_Work_As_Expected()
    {
        // Arrange
        SetupSetProperties();

        // Act
        await _socket.TurnOffAsync();

        // Assert
        VerifySetProperties(2, 1, false);
    }

    [Fact]
    public async Task TogglePower_Should_Work_As_Expected()
    {
        // Arrange
        SetupSetProperties();

        // Act
        await _socket.TogglePowerAsync();

        // Assert
        VerifySetProperties(4, 6, true);
    }

    [Fact]
    public async Task Get_Temperature_Should_Return_Correct_State()
    {
        // Arrange
        byte expected = 40;
        SetupGetProperties((2, 6, expected));

        // Act
        var t = await _socket.GetTemperatureAsync();

        // Assert
        VerifyGetProperties(2, 6);
        t.Should().Be(expected);
    }

    [Fact]
    public async Task Get_ElectricCurrent_Should_Return_Correct_State()
    {
        // Arrange
        ushort expected = 10;
        SetupGetProperties((5, 2, expected));

        // Act
        var ampere = await _socket.GetElectricCurrentAsync();

        // Assert
        VerifyGetProperties(5, 2);
        ampere.Should().Be(expected);
    }

    [Fact]
    public async Task Get_Voltage_Should_Return_Correct_State()
    {
        // Arrange
        ushort expected = 220;
        SetupGetProperties((5, 3, expected));

        // Act
        var voltage = await _socket.GetVoltageAsync();

        // Assert
        VerifyGetProperties(5, 3);
        voltage.Should().Be(expected);
    }

    [Fact]
    public async Task Get_ElectricPower_Should_Return_Correct_State()
    {
        // Arrange
        SetupGetProperties((5, 6, 1500));

        // Act
        var power = await _socket.GetElectricPowerAsync();

        // Assert
        VerifyGetProperties(5, 6);
        power.Should().Be(15.0f);
    }

    [Fact]
    public async Task Get_LedEnabled_Should_Return_Correct_State()
    {
        // Arrange
        SetupGetProperties((3, 1, false));

        // Act
        var expected = await _socket.GetLedEnabledAsync();

        // Assert
        VerifyGetProperties(3, 1);
        expected.Should().BeFalse();
    }

    [Fact]
    public async Task Set_LedEnabled_Should_Work_As_Expected()
    {
        // Arrange
        SetupSetProperties();

        // Act
        await _socket.SetLedEnabledAsync(true);

        // Assert
        VerifySetProperties(3, 1, true);
    }

    [Fact]
    public async Task Get_OverPowerEnabled_Should_Return_Correct_State()
    {
        // Arrange
        SetupGetProperties((7, 1, false));

        // Act
        var expected = await _socket.GetOverPowerEnabledAsync();

        // Assert
        VerifyGetProperties(7, 1);
        expected.Should().BeFalse();
    }

    [Fact]
    public async Task Set_OverPowerEnabled_Should_Work_As_Expected()
    {
        // Arrange
        SetupSetProperties();

        // Act
        await _socket.SetOverPowerEnabledAsync(true);

        // Assert
        VerifySetProperties(7, 1, true);
    }

    [Fact]
    public async Task Get_OverPowerThreshold_Should_Return_Correct_Data()
    {
        // Arrange
        SetupGetProperties((7, 2, 2500));

        // Act
        var threshold = await _socket.GetOverPowerThresholdAsync();

        // Assert
        VerifyGetProperties(7, 2);
        threshold.Should().Be(2500);
    }

    [Fact]
    public async Task Set_Correct_OverPowerThreshold_Should_Return_Work_As_Expected()
    {
        // Arrange
        SetupSetProperties();

        // Act
        await _socket.SetOverPowerThresholdAsync(2500);

        // Assert
        VerifySetProperties(7, 2, 2500);
    }
    
    [Fact]
    public async Task Set_InCorrect_OverPowerThreshold_Should_Throw_Exceptions()
    {
        // Arrange
        SetupSetProperties();

        // Act & Assert
        await _socket
            .Awaiting(x => x.SetOverPowerThresholdAsync(65530))
            .Should()
            .ThrowAsync<ArgumentOutOfRangeException>();
    }
}
