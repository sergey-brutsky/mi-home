using MiHomeUnitTests.Devices.Mqtt;
using Xunit;
using Moq;
using FluentAssertions;
using MiHomeLib.MqttGateway;
using System;
using System.Threading.Tasks;

namespace MiHomeUnitTests.Gateways.Mqtt;

public class XiaomiMultimodeGatewayTests : MqttDeviceTestBase
{
    private const string GW_DID = "216264671";
    private readonly MultimodeGateway _gw;

    public XiaomiMultimodeGatewayTests()
    {
        _gw = new MultimodeGateway(GW_DID, _miioTransport.Object, _mqttTransport.Object, _devicesDiscoverer.Object, _loggerFactory);

        // 4.0 defers the miIO.info request: the constructor no longer performs it.
        // The tests were written for 3.x, where that request took id 1, so ask for the information explicitly.
        _gw.GetInfoAsync().GetAwaiter().GetResult();
    }

    [Fact]
    public async Task Get_LedEnabled_Should_Return_Correct_Value()
    {
        // Arrange
        SetupGetProperties((6, 6, GW_DID, 1));

        // Act
        var ledEnabled = await _gw.GetLedEnabledAsync();

        // Assert
        VerifyGetProperties(6, 6, GW_DID);
        ledEnabled.Should().BeTrue();
    }

    [Fact]
    public async Task Set_LedEnabled_Should_Work_As_Expected()
    {
        // Arrange
        var expected = 0;
        SetupSetProperties();

        // Act
        await _gw.SetLedEnabledAsync(false);

        // Assert
        VerifySetProperties(6, 6, GW_DID, expected, 2);
    }

    [Fact]
    public async Task Get_ArmingMode_Returns_Correct_Mode()
    {
        // Arrange
        var expected = MultimodeGateway.ArmingModeValue.Sleep;

        SetupGetProperties((3, 1, GW_DID, expected));

        // Act
        var armingMode = await _gw.GetArmingModeAsync();

        // Assert
        VerifyGetProperties(3, 1, GW_DID);
        armingMode.Should().Be(expected);
    }

    [Fact]
    public async Task Set_ArmingMode_Should_Setup_Correct_Mode()
    {
        // Arrange
        var expected = MultimodeGateway.ArmingModeValue.Sleep;
        SetupSetProperties();

        // Act
        await _gw.SetArmingModeAsync(expected);

        // Assert
        VerifySetProperties(3, 1, GW_DID, (int)expected, 2);
    }

    [Fact]
    public async Task Get_AlarmState_Returns_Correct_State()
    {
        // Arrange
        var expected = MultimodeGateway.AlarmStateValue.NonSecurityAlarm;

        SetupGetProperties((3, 22, GW_DID, expected));

        // Act
        var alarmState = await _gw.GetAlarmStateAsync();

        // Assert
        VerifyGetProperties(3, 22, GW_DID);
        alarmState.Should().Be(expected);
    }

    [Fact]
    public async Task Set_AlarmState_Should_Setup_Correct_State()
    {
        // Arrange
        var expected = MultimodeGateway.AlarmStateValue.NoAlarm;
        SetupSetProperties();

        // Act
        await _gw.SetAlarmStateAsync(expected);

        // Assert
        VerifySetProperties(3, 22, GW_DID, (int)expected, 2);
    }

    [Fact]
    public async Task Get_DelayForArmingMode_Returns_Correct_Delay()
    {
        // Arrange
        byte expectedDelay = 5;

        SetupGetProperties((3, 18, GW_DID, expectedDelay));

        // Act
        var delay = await _gw.GetDelayTimeForArmingModeAsync(MultimodeGateway.ArmingModeValue.Sleep);

        // Assert
        VerifyGetProperties(3, 18, GW_DID);
        delay.Should().Be(expectedDelay);
    }

    [Fact]
    public async Task Set_DelayForArmingMode_Should_Work_As_Expected()
    {
        // Arrange
        byte expected = 50;
        SetupSetProperties();

        // Act
        await _gw.SetDelayTimeForArmingModeAsync(MultimodeGateway.ArmingModeValue.Sleep, expected);

        // Assert
        VerifySetProperties(3, 18, GW_DID, expected, 2);
    }

    [Fact]
    public async Task Set_Incorrect_DelayForArmingMode_Should_Throw_Exception()
    {
        // Arrange
        byte expected = 65;
        SetupSetProperties();

        // Act
        var result = _gw.Awaiting(x => x.SetDelayTimeForArmingModeAsync(MultimodeGateway.ArmingModeValue.Sleep, expected));

        // Assert
        await result.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task Get_AlarmDurationForArmingMode_Returns_Correct_Duration()
    {
        // Arrange
        uint expected = 1_000_000;

        SetupGetProperties((3, 19, GW_DID, expected));

        // Act
        var duration = await _gw.GetAlarmDurationForArmingModeAsync(MultimodeGateway.ArmingModeValue.Sleep);

        // Assert
        VerifyGetProperties(3, 19, GW_DID);
        duration.Should().Be(expected);
    }

    [Fact]
    public async Task Set_AlarmDurationForArmingMode_Should_Work_As_Expected()
    {
        // Arrange
        uint expected = 2_000_000;
        SetupSetProperties();

        // Act
        await _gw.SetAlarmDurationForArmingModeAsync(MultimodeGateway.ArmingModeValue.Sleep, expected);

        // Assert
        VerifySetProperties(3, 19, GW_DID, expected, 2);
    }

    [Fact]
    public async Task Set_Incorrect_AlarmDurationForArmingMode_Should_Throw_Exception()
    {
        // Arrange
        uint expected = 3_000_000_000;
        SetupSetProperties();

        // Act
        var result = _gw.Awaiting(x => x.SetAlarmDurationForArmingModeAsync(MultimodeGateway.ArmingModeValue.Sleep, expected));

        // Assert
        await result
            .Should()
            .ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task Get_AlarmVolumenForArmingMode_Returns_Correct_VolumeLevel()
    {
        // Arrange
        var expected = MultimodeGateway.VolumeLevelValue.Middle;
        SetupGetProperties((3, 20, GW_DID, expected));

        // Act
        var volumeLevel = await _gw.GetAlarmVolumeForArmingModeAsync(MultimodeGateway.ArmingModeValue.Sleep);

        // Assert
        VerifyGetProperties(3, 20, GW_DID);
        volumeLevel.Should().Be(expected);
    }

    [Fact]
    public async Task Set_AlarmVolumenForArmingMode_Should_Work_As_Expected()
    {
        // Arrange
        var expected = MultimodeGateway.VolumeLevelValue.High;
        SetupSetProperties();

        // Act
        await _gw.SetAlarmVolumeForArmingModeAsync(MultimodeGateway.ArmingModeValue.Sleep, expected);

        // Assert
        VerifySetProperties(3, 20, GW_DID, expected, 2);
    }
}
