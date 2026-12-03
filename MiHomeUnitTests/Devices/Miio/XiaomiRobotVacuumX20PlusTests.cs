using MiHomeUnitTests.Infrastructure;
using Xunit;
using MiHomeLib.MiioDevices;
using Moq;
using FluentAssertions;
using MiHomeLib;

namespace MiHomeUnitTests.Devices.Miio;

public partial class XiaomiRobotVacuumX20PlusTests : MiioDeviceTestBase
{
    private readonly XiaomiRobotVacuumX20Plus _miRobot;

    public XiaomiRobotVacuumX20PlusTests()
    {
        SetupMiioInfo();

        // 4.0 defers the miIO.info request: the constructor no longer performs it.
        _miRobot = Initialize(new XiaomiRobotVacuumX20Plus(_miioTransport.Object));
    }

    [Fact]
    public void ToString_Returns_Valid_State()
    {
        // Act
        var str = _miRobot.ToString();

        // Assert        
        str.Should().Contain($"Model: {XiaomiRobotVacuumX20Plus.MARKET_MODEL} {XiaomiRobotVacuumX20Plus.MODEL}");
    }

    [Fact]
    public void StartCleaning_Should_Work_As_Expected()
    {
        // Arrange
        SetupCallAction();

        // Act
        _miRobot.StartCleaningAsync();

        // Assert - SIID 2, AIID 1 (start-sweep)
        VerifyCallAction(2, 1);
    }

    [Fact]
    public void StopCleaning_Should_Work_As_Expected()
    {
        // Arrange
        SetupCallAction();

        // Act
        _miRobot.StopCleaningAsync();

        // Assert - SIID 4, AIID 2 (stop-clean from vacuum-extend service)
        VerifyCallAction(4, 2);
    }

    [Fact]
    public void Pause_Should_Work_As_Expected()
    {
        // Arrange
        SetupCallAction();

        // Act
        _miRobot.PauseAsync();

        // Assert - SIID 2, AIID 2 (stop-sweeping / pause cleanup)
        VerifyCallAction(2, 2);
    }

    [Fact]
    public void GoHome_Should_Work_As_Expected()
    {
        // Arrange
        SetupCallAction();

        // Act
        _miRobot.GoHomeAsync();

        // Assert - SIID 3, AIID 1 (start-charge from battery service)
        VerifyCallAction(3, 1);
    }

    [Fact]
    public void FindMe_Should_Work_As_Expected()
    {
        // Arrange
        SetupCallAction();

        // Act
        _miRobot.FindMeAsync();

        // Assert - SIID 7, AIID 1 (position from audio service)
        VerifyCallAction(7, 1);
    }
}
