using Xunit;
using FluentAssertions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MiHomeLib.Devices;
using MiHomeLib.Helpers;

namespace MiHomeUnitTests.Devices.Mqtt;
public class XiaomiSmartHumanBodySensor2Tests: ProtocolDeviceTestBase
{
    private readonly XiaomiSmartHumanBodySensor2 _motionSensor2;
    private static readonly DateTime ReceivedAt = new(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc);

    public XiaomiSmartHumanBodySensor2Tests() => _motionSensor2 = CreateLumiBleProtocolDevice<XiaomiSmartHumanBodySensor2>(XiaomiSmartHumanBodySensor2.PDID);

    [Theory]
    [InlineData(15, "000000", XiaomiSmartHumanBodySensor2.MotionState.Unknown)]
    [InlineData(15, "000100", XiaomiSmartHumanBodySensor2.MotionState.Unknown)]
    public void Check_OnMotionDetected_Event(int eid, string edata, XiaomiSmartHumanBodySensor2.MotionState oldState)
    {
        // Arrange
        var changes = new List<ValueChange<XiaomiSmartHumanBodySensor2.MotionState>>();

        _motionSensor2.Motion.Should().Be(oldState);

        _motionSensor2.OnMotionDetectedAsync += change =>
        {
            changes.Add(change);
            _motionSensor2.Motion.Should().Be((XiaomiSmartHumanBodySensor2.MotionState)int.Parse(edata));
            return Task.CompletedTask;
        };

        // Act
        MessageReception.Run(ReceivedAt, () => _motionSensor2.ParseData(SetupBleAsyncEventParams(eid, edata).ToString()));

        // Assert
        changes.Should().Equal(new ValueChange<XiaomiSmartHumanBodySensor2.MotionState>(
            oldState, (XiaomiSmartHumanBodySensor2.MotionState)int.Parse(edata), ReceivedAt));
    }

    [Theory]
    [InlineData(4120, "01", XiaomiSmartHumanBodySensor2.LightState.Unknown)]
    [InlineData(4120, "00", XiaomiSmartHumanBodySensor2.LightState.Unknown)]
    public void Check_OnLightChange_Event(int eid, string edata, XiaomiSmartHumanBodySensor2.LightState oldState)
    {
        // Arrange
        var changes = new List<ValueChange<XiaomiSmartHumanBodySensor2.LightState>>();

        _motionSensor2.Light.Should().Be(oldState);

        _motionSensor2.OnLightChangeAsync += change =>
        {
            changes.Add(change);
            _motionSensor2.Light.Should().Be((XiaomiSmartHumanBodySensor2.LightState)int.Parse(edata));
            return Task.CompletedTask;
        };

        // Act
        MessageReception.Run(ReceivedAt, () => _motionSensor2.ParseData(SetupBleAsyncEventParams(eid, edata).ToString()));

        // Assert
        changes.Should().Equal(new ValueChange<XiaomiSmartHumanBodySensor2.LightState>(
            oldState, (XiaomiSmartHumanBodySensor2.LightState)int.Parse(edata), ReceivedAt));
    }

    [Theory]
    [InlineData(4119, "78000000", XiaomiSmartHumanBodySensor2.NoMotionState.Idle120Seconds)]
    [InlineData(4119, "2C010000", XiaomiSmartHumanBodySensor2.NoMotionState.Idle300Seconds)]
    public void Check_OnNoMotionDetected_Event(int eid, string edata, XiaomiSmartHumanBodySensor2.NoMotionState state)
    {
        // Arrange
        var changes = new List<ValueChange<XiaomiSmartHumanBodySensor2.NoMotionState>>();

        _motionSensor2.OnNoMotionDetectedAsync += change =>
        {
            changes.Add(change);
            return Task.CompletedTask;
        };

        // Act
        MessageReception.Run(ReceivedAt, () => _motionSensor2.ParseData(SetupBleAsyncEventParams(eid, edata).ToString()));

        // Assert: no idle duration has been reported before, so the previous value is the default
        changes.Should().Equal(new ValueChange<XiaomiSmartHumanBodySensor2.NoMotionState>(
            default, state, ReceivedAt));
    }
    [Fact]
    public void Motion_And_Light_Repeats_Are_Suppressed()
    {
        var motions = new List<ValueChange<XiaomiSmartHumanBodySensor2.MotionState>>();
        var lights = new List<ValueChange<XiaomiSmartHumanBodySensor2.LightState>>();
        _motionSensor2.OnMotionDetectedAsync += change => { motions.Add(change); return Task.CompletedTask; };
        _motionSensor2.OnLightChangeAsync += change => { lights.Add(change); return Task.CompletedTask; };
        foreach (var data in new[] { "000000", "000000", "000100", "000100" })
            _motionSensor2.ParseData(SetupBleAsyncEventParams(15, data).ToString());
        foreach (var data in new[] { "00", "00", "01", "01" })
            _motionSensor2.ParseData(SetupBleAsyncEventParams(4120, data).ToString());
        motions.Select(change => change.Previous).Should().Equal(
            XiaomiSmartHumanBodySensor2.MotionState.Unknown,
            XiaomiSmartHumanBodySensor2.MotionState.MotionWithoutLight);
        lights.Select(change => change.Previous).Should().Equal(
            XiaomiSmartHumanBodySensor2.LightState.Unknown,
            XiaomiSmartHumanBodySensor2.LightState.LightOff);
        _motionSensor2.Motion.Should().Be(XiaomiSmartHumanBodySensor2.MotionState.MotionWithLight);
        _motionSensor2.Light.Should().Be(XiaomiSmartHumanBodySensor2.LightState.LightOn);
    }

    [Fact]
    public void Idle_Reports_Are_Not_Deduplicated()
    {
        var changes = new List<ValueChange<XiaomiSmartHumanBodySensor2.NoMotionState>>();
        _motionSensor2.OnNoMotionDetectedAsync += change => { changes.Add(change); return Task.CompletedTask; };
        var report = SetupBleAsyncEventParams(4119, "2c010000").ToString();
        var first = ReceivedAt;
        var second = first.AddSeconds(1);
        MessageReception.Run(first, () => _motionSensor2.ParseData(report));
        MessageReception.Run(second, () => _motionSensor2.ParseData(report));
        changes.Should().Equal(
            new ValueChange<XiaomiSmartHumanBodySensor2.NoMotionState>(
                default, XiaomiSmartHumanBodySensor2.NoMotionState.Idle300Seconds, first),
            new ValueChange<XiaomiSmartHumanBodySensor2.NoMotionState>(
                XiaomiSmartHumanBodySensor2.NoMotionState.Idle300Seconds, XiaomiSmartHumanBodySensor2.NoMotionState.Idle300Seconds, second));
    }

    [Fact]
    public void Battery_Reports_Update_Description_And_Pass_Previous_Value()
    {
        var changes = new List<ValueChange<byte>>();
        _motionSensor2.ToString().Should().Contain("BatteryPercent: Unknown");
        _motionSensor2.OnBatteryPercentChangeAsync += change => { changes.Add(change); return Task.CompletedTask; };
        var times = new[] { ReceivedAt, ReceivedAt.AddSeconds(1), ReceivedAt.AddSeconds(2) };
        var values = new[] { "00", "64", "64" };
        for (var index = 0; index < values.Length; index++)
        {
            var value = values[index];
            MessageReception.Run(times[index], () => _motionSensor2.ParseData(SetupBleAsyncEventParams(4106, value).ToString()));
        }
        changes.Should().Equal(
            new ValueChange<byte>(0, 0, times[0]),
            new ValueChange<byte>(0, 100, times[1]),
            new ValueChange<byte>(100, 100, times[2]));
        _motionSensor2.ToString().Should().Contain("BatteryPercent: 100%");
    }

    [Theory]
    [InlineData(15, "0000")]
    [InlineData(4120, "0001")]
    [InlineData(4119, "7800")]
    [InlineData(4106, "0000")]
    public void Invalid_Length_Does_Not_Update_State(int eid, string data)
    {
        var before = _motionSensor2.ToString();
        System.Action parse = () => _motionSensor2.ParseData(SetupBleAsyncEventParams(eid, data).ToString());
        parse.Should().NotThrow();
        _loggerFactory.Entries.Should().Contain(entry => entry.Level == Microsoft.Extensions.Logging.LogLevel.Warning && entry.Message.Contains(eid.ToString()));
        _motionSensor2.ToString().Should().Be(before);
    }
    [Fact]
    public void Unknown_Codes_Produce_Unknown_States()
    {
        _motionSensor2.ParseData(SetupBleAsyncEventParams(15, "000100").ToString());
        _motionSensor2.ParseData(SetupBleAsyncEventParams(4120, "01").ToString());
        _motionSensor2.ParseData(SetupBleAsyncEventParams(15, "ffffff").ToString());
        _motionSensor2.ParseData(SetupBleAsyncEventParams(4120, "FF").ToString());
        _motionSensor2.Motion.Should().Be(XiaomiSmartHumanBodySensor2.MotionState.Unknown);
        _motionSensor2.Light.Should().Be(XiaomiSmartHumanBodySensor2.LightState.Unknown);
    }
}
