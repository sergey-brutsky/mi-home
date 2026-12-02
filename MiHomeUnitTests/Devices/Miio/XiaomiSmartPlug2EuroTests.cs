using MiHomeUnitTests.Infrastructure;
using Xunit;
using MiHomeLib.MiioDevices;
using Moq;
using FluentAssertions;
using AutoFixture;
using MiHomeLib;
using System;
using System.Threading.Tasks;

namespace MiHomeUnitTests.Devices.Miio;

public class XiaomiSmartPlug2EuroTests : MiioDeviceTestBase
{
    private readonly XiaomiSmartPlug2Euro _plug;
    private readonly Fixture _fixture;

    public XiaomiSmartPlug2EuroTests()
    {
        _fixture = new Fixture();

        SetupMiioInfo();

        // 4.0 defers the miIO.info request: the constructor no longer performs it.
        _plug = Initialize(new XiaomiSmartPlug2Euro(_miioTransport.Object));
    }

    [Fact]
    public void ToString_Returns_Valid_State()
    {
        // Act
        var str = _plug.ToString();

        // Assert        
        str.Should().Contain($"Model: {XiaomiSmartPlug2Euro.MARKET_MODEL} {XiaomiSmartPlug2Euro.MODEL}");
    }

    [Fact]
    public async Task GetPowerState_Should_Return_Correct_Value()
    {
        // Arrange
        SetupGetProperties((2, 1, true));

        // Act
        var turnedOn = await _plug.GetPowerStateAsync();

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
        await _plug.TurnOnAsync();

        // Assert
        VerifySetProperties(2, 1, true);
    }

    [Fact]
    public async System.Threading.Tasks.Task Async_Members_Send_Expected_Requests()
    {
        SetupGetProperties((2, 1, true));
        SetupSetProperties();

        (await _plug.GetPowerStateAsync()).Should().BeTrue();
        await _plug.TurnOnAsync();

        VerifyGetProperties(2, 1, "2-1");
        VerifySetProperties(2, 1, true, initialId: 3);
    }

    [Fact]
    public async System.Threading.Tasks.Task Async_Setter_Validates_Threshold()
    {
        var setAsync = () => _plug.SetChargingProtectionPowerThresholdAsync(1);

        await setAsync.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task TurnOff_Should_Work_As_Expected()
    {
        // Arrange
        SetupSetProperties();

        // Act
        await _plug.TurnOffAsync();

        // Assert
        VerifySetProperties(2, 1, false);
    }

    [Fact]
    public async Task TogglePower_Should_Work_As_Expected()
    {
        // Arrange
        SetupCallAction();

        // Act
        await _plug.TogglePowerAsync();

        // Assert
        VerifyCallAction(2, 1);
    }

    [Fact]
    public async Task Get_DefaultPowerOnState_Should_Return_Correct_State()
    {
        // Arrange
        var expected = (byte)(_fixture.Create<byte>() % 3);
        SetupGetProperties((2, 2, expected));

        // Act
        var defaultPowerOnState = await _plug.GetDefaultPowerOnStateAsync();

        // Assert
        VerifyGetProperties(2, 2);
        ((byte)defaultPowerOnState).Should().Be(expected);
    }

    [Fact]
    public async Task Set_DefaultPowerOnState_Should_Work_As_Expected()
    {
        // Arrange
        var expected = XiaomiSmartPlug2Euro.PowerOnState.TurnOffPower;
        SetupSetProperties();

        // Act
        await _plug.SetDefaultPowerOnStateAsync(expected);

        // Assert
        VerifySetProperties(2, 2, (byte)expected);
    }

    [Fact]
    public async Task Get_DeviceFaultState_Should_Return_Correct_State()
    {
        // Arrange
        var expected = (byte)(_fixture.Create<byte>() % 3);
        SetupGetProperties((2, 3, expected));

        // Act
        var deviceFaultState = await _plug.GetDeviceFaultStateAsync();

        // Assert
        VerifyGetProperties(2, 3);
        ((byte)deviceFaultState).Should().Be(expected);
    }

    [Fact]
    public async Task Get_ChargingProtectionEnabled_Should_Return_Correct_State()
    {
        // Arrange
        SetupGetProperties((4, 1, false));

        // Act
        var state = await _plug.GetChargingProtectionEnabledAsync();

        // Assert
        VerifyGetProperties(4, 1);
        state.Should().BeFalse();
    }

    [Fact]
    public async Task Set_ChargingProtectionEnabled_Should_Work_As_Expected()
    {
        // Arrange
        SetupSetProperties();

        // Act
        await _plug.SetChargingProtectionEnabledAsync(true);

        // Assert
        VerifySetProperties(4, 1, true);
    }

    [Fact]
    public async Task Get_ChargingProtectionPowerThreshold_Should_Return_Correct_State()
    {
        // Arrange
        ushort expected = 10;
        SetupGetProperties((4, 2, expected));

        // Act
        var threshold = await _plug.GetChargingProtectionPowerThresholdAsync();

        // Assert
        VerifyGetProperties(4, 2);
        threshold.Should().Be(expected);
    }

    [Fact]
    public async Task Set_ChargingProtectionPowerThreshold_Should_Work_As_Expected()
    {
        // Arrange
        ushort expected = 20;
        SetupSetProperties();

        // Act
        await _plug.SetChargingProtectionPowerThresholdAsync(expected);

        // Assert
        VerifySetProperties(4, 2, expected);
    }

    [Fact]
    public async Task Set_Incorrect_ChargingProtectionPowerThreshold_Should_Throw_Exception()
    {
        // Arrange
        ushort expected = 1500;
        SetupSetProperties();

        // Act & Assert
        await _plug
            .Awaiting(x => x.SetChargingProtectionPowerThresholdAsync(expected))
            .Should()
            .ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task Get_ChargingProtectionTime_Should_Return_Correct_State()
    {
        // Arrange
        ushort expected = 10;
        SetupGetProperties((4, 3, expected));

        // Act
        var time = await _plug.GetChargingProtectionTimeAsync();

        // Assert
        VerifyGetProperties(4, 3);
        time.Should().Be(expected);
    }

    [Fact]
    public async Task Set_ChargingProtectionTime_Should_Work_As_Expected()
    {
        // Arrange
        ushort expected = 20;
        SetupSetProperties();

        // Act
        await _plug.SetChargingProtectionTimeAsync(expected);

        // Assert
        VerifySetProperties(4, 3, expected);
    }

    [Fact]
    public async Task Set_Incorrect_ChargingProtectionTime_Should_Throw_Exception()
    {
        // Arrange
        ushort expected = 0;
        SetupSetProperties();

        // Act & Assert
        await _plug
            .Awaiting(x => x.SetChargingProtectionTimeAsync(expected))
            .Should()
            .ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task Get_CyclingEnabled_Should_Return_Correct_State()
    {
        // Arrange
        SetupGetProperties((5, 1, false));

        // Act
        var cycling = await _plug.GetCyclingEnabledAsync();

        // Assert
        VerifyGetProperties(5, 1);
        cycling.Should().BeFalse();
    }

    [Fact]
    public async Task Set_CyclingEnabled_Should_Work_As_Expected()
    {
        // Arrange
        SetupSetProperties();

        // Act
        await _plug.SetCyclingEnabledAsync(true);

        // Assert
        VerifySetProperties(5, 1, true);
    }

    [Fact]
    public async Task Get_CyclingData_Should_Return_Correct_Data()
    {
        // Arrange
        SetupGetProperties((5, 2, "2;3;0;5"));

        // Act
        var (minutesOn, minutesOff, cycleState, cyclesCount) = await _plug.GetCycleDataAsync();

        // Assert
        VerifyGetProperties(5, 2);
        minutesOn.Should().Be(2);
        minutesOff.Should().Be(3);
        cycleState.Should().Be(XiaomiSmartPlug2Euro.CycleState.TurnOff);
        cyclesCount.Should().Be(5);
    }

    [Fact]
    public async Task Set_CyclingData_Should_Return_Work_As_Expected()
    {
        // Arrange
        SetupSetProperties();

        // Act
        await _plug.SetCycleDataAsync((10, 20, XiaomiSmartPlug2Euro.CycleState.RestoreLast, 10));

        // Assert
        VerifySetProperties(5, 2, string.Empty, "10;20;2;10");
    }

    [Fact]
    public async Task Set_Incorrect_CyclingData_Should_Throw_Exception()
    {
        // Arrange
        SetupSetProperties();

        // Act & Assert
        await _plug
            .Awaiting(x => x.SetCycleDataAsync((0, 20, XiaomiSmartPlug2Euro.CycleState.RestoreLast, 10)))
            .Should()
            .ThrowAsync<ArgumentOutOfRangeException>();

        await _plug
            .Awaiting(x => x.SetCycleDataAsync((10, 0, XiaomiSmartPlug2Euro.CycleState.RestoreLast, 10)))
            .Should()
            .ThrowAsync<ArgumentOutOfRangeException>();

        await _plug
            .Awaiting(x => x.SetCycleDataAsync((10, 20, XiaomiSmartPlug2Euro.CycleState.RestoreLast, 11)))
            .Should()
            .ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task Get_PhysicalControlBlocked_Should_Return_Correct_State()
    {
        // Arrange
        SetupGetProperties((7, 1, false));

        // Act
        var lockState = await _plug.GetPhysicalControlBlockedAsync();

        // Assert
        VerifyGetProperties(7, 1);
        lockState.Should().BeFalse();
    }

    [Fact]
    public async Task Set_PhysicalControlBlocked_Should_Work_As_Expected()
    {
        // Arrange
        SetupSetProperties();

        // Act
        await _plug.SetPhysicalControlBlockedAsync(true);

        // Assert
        VerifySetProperties(7, 1, true);
    }

    [Fact]
    public async Task Get_MaxPowerLimitEnabled_Should_Return_Correct_State()
    {
        // Arrange
        SetupGetProperties((9, 1, false));

        // Act
        var expected = await _plug.GetMaxPowerLimitEnabledAsync();

        // Assert
        VerifyGetProperties(9, 1);
        expected.Should().BeFalse();
    }

    [Fact]
    public async Task Set_MaxPowerLimitEnabled_Should_Work_As_Expected()
    {
        // Arrange
        SetupSetProperties();

        // Act
        await _plug.SetMaxPowerLimitEnabledAsync(true);

        // Assert
        VerifySetProperties(9, 1, true);
    }

    [Fact]
    public async Task Get_MaxPowerThreshold_Should_Return_Correct_Data()
    {
        // Arrange
        SetupGetProperties((9, 2, 2000));

        // Act
        var threshold = await _plug.GetMaxPowerThresholdAsync();

        // Assert
        VerifyGetProperties(9, 2);
        threshold.Should().Be(2000);
    }

    [Fact]
    public async Task Set_MaxPowerThreshold_Should_Return_Work_As_Expected()
    {
        // Arrange
        SetupSetProperties();

        // Act
        await _plug.SetMaxPowerThresholdAsync(3500);

        // Assert
        VerifySetProperties(9, 2, 3500);
    }

    [Fact]
    public async Task Set_Incorrect_MaxPowerThreshold_Should_Throw_Exception()
    {
        // Arrange
        SetupSetProperties();

        // Act & Assert
        await _plug
            .Awaiting(x => x.SetMaxPowerThresholdAsync(200))
            .Should()
            .ThrowAsync<ArgumentOutOfRangeException>();

        await _plug
            .Awaiting(x => x.SetMaxPowerThresholdAsync(4000))
            .Should()
            .ThrowAsync<ArgumentOutOfRangeException>();

        await _plug
            .Awaiting(x => x.SetMaxPowerThresholdAsync(350))
            .Should()
            .ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task Get_CurrentElectricPower_Should_Return_Correct_Data()
    {
        // Arrange
        SetupGetProperties((11, 2, 300));

        // Act
        var watts = await _plug.GetCurrentElectricPowerAsync();

        // Assert
        VerifyGetProperties(11, 2);
        watts.Should().Be(300);
    }

    [Fact]
    public async Task Get_LedEnabled_Should_Return_Correct_State()
    {
        // Arrange
        SetupGetProperties((13, 1, false));

        // Act
        var expected = await _plug.GetLedEnabledAsync();

        // Assert
        VerifyGetProperties(13, 1);
        expected.Should().BeFalse();
    }

    [Fact]
    public async Task Set_LedEnabled_Should_Work_As_Expected()
    {
        // Arrange
        SetupSetProperties();

        // Act
        await _plug.SetLedEnabledAsync(true);

        // Assert
        VerifySetProperties(13, 1, true);
    }    
}
