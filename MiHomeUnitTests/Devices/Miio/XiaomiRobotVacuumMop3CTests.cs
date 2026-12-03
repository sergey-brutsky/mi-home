using MiHomeUnitTests.Infrastructure;
using Xunit;
using MiHomeLib.MiioDevices;
using Moq;
using FluentAssertions;
using AutoFixture;
using System;
using System.Threading.Tasks;
using MiHomeLib;

namespace MiHomeUnitTests.Devices.Miio;

public class XiaomiRobotVacuumMop3CTests : MiioDeviceTestBase
{
    private readonly XiaomiRobotVacuumMop3C _miRobot;
    private readonly Fixture _fixture;

    public XiaomiRobotVacuumMop3CTests()
    {
        _fixture = new Fixture();

        SetupMiioInfo();

        // 4.0 defers the miIO.info request: the constructor no longer performs it.
        _miRobot = Initialize(new XiaomiRobotVacuumMop3C(_miioTransport.Object));
    }

    [Fact]
    public async Task Status_Snapshot_Reads_State_Battery_And_Settings_In_One_Request()
    {
        SetupGetProperties((2, 1, 5), (3, 1, 75), (2, 4, 1), (2, 8, 0), (4, 2, 8));

        var result = await _miRobot.GetStatusAsync();

        result.Should().Be(new XiaomiRobotVacuumMop3C.DeviceStatus(XiaomiRobotVacuumMop3C.Status.Sweeping,
            75, XiaomiRobotVacuumMop3C.CleaningMode.SweepAndMop, XiaomiRobotVacuumMop3C.SweepType.Global, 8));
        VerifyGetProperties(2, (2, 1), (3, 1), (2, 4), (2, 8), (4, 2));
    }

    [Fact]
    public async Task Status_Snapshot_Rejects_Invalid_Field_With_Context()
    {
        SetupGetProperties((2, 1, 5), (3, 1, "invalid"), (2, 4, 1), (2, 8, 0), (4, 2, 8));
        Func<Task> read = () => _miRobot.GetStatusAsync();

        await read.Should().ThrowAsync<InvalidOperationException>().WithMessage("*Mop 3C status*");
    }

    [Fact]
    public void ToString_Returns_Valid_State()
    {
        // Act
        var str = _miRobot.ToString();

        // Assert        
        str.Should().Contain($"Model: {XiaomiRobotVacuumMop3C.MARKET_MODEL} {XiaomiRobotVacuumMop3C.MODEL}");
    }

    [Fact]
    public async Task GetBatteryPercent_Show_Return_Correct_Percentage()
    {
        // Arrange
        var expected = (ushort)(_fixture.Create<ushort>() % 100);
        SetupGetProperties((3,1, expected));

        // Act
        var percentage = await _miRobot.GetBatteryPercentAsync();

        // Assert
        VerifyGetProperties(3, 1);
        percentage.Should().Be(expected);
    }

    [Fact]
    public async Task GetStatus_Should_Return_Correct_Status()
    {
        // Arrange
        var expected = (ushort)(_fixture.Create<ushort>() % 9);
        SetupGetProperties((2, 1, expected));

        // Act
        var status = (ushort)await _miRobot.GetStateAsync();

        // Assert
        VerifyGetProperties(2, 1);
        status.Should().Be(expected);
    }

    [Fact]
    public async Task SetCleaningMode_Should_Work_As_Expected()
    {
        // Arrange
        var expected = XiaomiRobotVacuumMop3C.CleaningMode.SweepAndMop;
        SetupSetProperties();

        // Act
        await _miRobot.SetCleaningModeAsync(expected);

        // Assert
        VerifySetProperties(2, 4, (int)expected);
    }

    [Fact]
    public async Task GetCleaningMode_Should_Return_Correct_Mode()
    {
        // Arrange
        var expected = (ushort)(_fixture.Create<ushort>() % 3);
        SetupGetProperties((2,4,expected));

        // Act
        var cleaningMode = (ushort)await _miRobot.GetCleaningModeAsync();

        // Assert
        VerifyGetProperties(2, 4);
        cleaningMode.Should().Be(expected);
    }

    [Fact]
    public async Task SetSweepType_Should_Work_As_Expected()
    {
        // Arrange
        var expected = XiaomiRobotVacuumMop3C.SweepType.Mop;
        SetupSetProperties();

        // Act
        await _miRobot.SetSweepTypeAsync(expected);

        // Assert
        VerifySetProperties(2, 8, (int)expected);
    }

    [Fact]
    public async Task GetSweepType_Should_Return_Correct_SweepType()
    {
        // Arrange
        var expected = (ushort)(_fixture.Create<ushort>() % 9);
        SetupGetProperties((2,8,expected));

        // Act
        var sweepType = (ushort)await _miRobot.GetSweepTypeAsync();

        // Assert
        VerifyGetProperties(2, 8);
        sweepType.Should().Be(expected);
    }

    [Fact]
    public async Task FindMe_Should_Work_As_Expected()
    {
        // Arrange
        SetupSetProperties();

        // Act
        await _miRobot.FindMeAsync();

        // Assert
        VerifySetProperties(4, 1, null);
    }

    [Fact]
    public async Task StartCleaning_Should_Work_As_Expected()
    {
        // Arrange
        var expected = XiaomiRobotVacuumMop3C.CleaningType.SweepAndMop;
        SetupCallAction();

        // Act
        await _miRobot.StartCleaningAsync(expected);

        // Assert
        VerifyCallAction(2, (int)expected);
    }

    [Fact]
    public async Task StopCleaning_Should_Work_As_Expected()
    {
        // Arrange
        SetupCallAction();

        // Act
        await _miRobot.StopCleaningAsync();

        // Assert
        VerifyCallAction(2, 2);
    }

    [Fact]
    public async Task GoHome_Should_Work_As_Expected()
    {
        // Arrange
        SetupCallAction();

        // Act
        await _miRobot.GoHomeAsync();

        // Assert
        VerifyCallAction(3, 1);
    }

    [Fact]
    public async Task SetVoiceLevel_With_Wrong_Input_Should_Throws_Exception()
    {
        // Arrange
        SetupCallAction();

        // Act
        // Assert
        await _miRobot.Awaiting(x => x.SetVoiceLevelAsync(25)).Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task SetVoiceLevel_Should_Work_As_Expected()
    {
        // Arrange
        ushort expected = 5;
        SetupSetProperties();

        // Act
        await _miRobot.SetVoiceLevelAsync(expected);

        // Assert
        VerifySetProperties(4, 2, expected);
    }

    [Fact]
    public async Task GetVoiceLevel_Should_Return_Correct_Level()
    {
        // Arrange
        var expected = (ushort)(_fixture.Create<ushort>() % 11);
        SetupGetProperties([(4, 2, expected)]);

        // Act
        var voiceLevel = await _miRobot.GetVoiceLevelAsync();

        // Assert
        VerifyGetProperties(4, 2);
        voiceLevel.Should().Be(expected);
    }

    [Fact]
    public async Task GetDndSettings_Should_Return_Correct_Settings()
    {
        // Arrange
        SetupGetProperties((12, 7, new[] { 1, 23, 05, 08, 10 }));

        // Act
        var settings = await _miRobot.GetDndSettingsAsync();

        // Assert
        VerifyGetProperties(12, 7);
        settings.IsNoDisturbingEnabled.Should().BeTrue();
        settings.DndStartingHour.Should().Be(23);
        settings.DndStartingMinute.Should().Be(05);
        settings.DndEndingHour.Should().Be(08);
        settings.DndEndingMinute.Should().Be(10);
    }

    [Fact]
    public async Task GetConsumables_Should_Return_Correct_Data()
    {
        // Arrange
        SetupGetProperties(
            (7, 8, 57), 
            (7, 9, 103), 
            (7, 10, 78), 
            (7, 11, 283), 
            (7, 12, 96), 
            (7, 13, 174), 
            (7, 14, 91), 
            (7, 15, 164) 
        );

        // // Act
        var consumablesInfo = await _miRobot.GetConsumablesAsync();

        // // Assert
        VerifyGetProperties(2,(7,8),(7,9),(7,10),(7,11),(7,12),(7,13),(7,14),(7,15));

        consumablesInfo.SideBrushLifePercent.Should().Be(57);
        consumablesInfo.SideBrushLifeHours.Should().Be(103);
        consumablesInfo.MainBrushLifePercent.Should().Be(78);
        consumablesInfo.MainBrushLifeHours.Should().Be(283);
        consumablesInfo.HepaFilterLifePercent.Should().Be(96);
        consumablesInfo.HepaFilterLifeHours.Should().Be(174);
        consumablesInfo.MopLifePercent.Should().Be(91);
        consumablesInfo.MopLifeHours.Should().Be(164);
    }
}
