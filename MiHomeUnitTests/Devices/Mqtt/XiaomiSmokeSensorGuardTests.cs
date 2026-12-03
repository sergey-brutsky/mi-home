using Xunit;
using FluentAssertions;
using System;
using System.Threading.Tasks;
using MiHomeLib.Devices;
using MiHomeLib.Helpers;

namespace MiHomeUnitTests.Devices.Mqtt;

public class XiaomiSmokeSensorGuardTests: ProtocolDeviceTestBase
{
    private readonly XiaomiSmokeSensorGuard _smokeAlarm;

    public XiaomiSmokeSensorGuardTests() => _smokeAlarm = CreateLumiBleProtocolDevice<XiaomiSmokeSensorGuard>(XiaomiSmokeSensorGuard.PDID);

    [Theory]
    [InlineData(4117, "00", XiaomiSmokeSensorGuard.SmokeState.Unknown)]
    [InlineData(4117, "01", XiaomiSmokeSensorGuard.SmokeState.NoSmokeDetected)]
    public void Check_OnSmokeChange_Event(int eid, string edata, XiaomiSmokeSensorGuard.SmokeState oldState)
    {
        // Arrange
        var expectedState = (XiaomiSmokeSensorGuard.SmokeState)int.Parse(edata);
        ValueChange<XiaomiSmokeSensorGuard.SmokeState>? change = null;

        if (oldState != XiaomiSmokeSensorGuard.SmokeState.Unknown)
            _smokeAlarm.ParseData(SetupBleAsyncEventParams(4117, ((int)oldState).ToString("x2")).ToString());

        _smokeAlarm.OnSmokeChangeAsync += (value) =>
         {
            change = value;
            _smokeAlarm.Smoke.Should().Be(expectedState);
            return Task.CompletedTask;
        };

        // Act
        var receivedAt = new DateTime(2026, 11, 28, 12, 34, 56, DateTimeKind.Utc);
        MessageReception.Run(receivedAt,
            () => _smokeAlarm.ParseData(SetupBleAsyncEventParams(eid, edata).ToString()));

        // Assert
        change.Should().NotBeNull();
        change.Value.Previous.Should().Be(oldState);
        change.Value.Current.Should().Be(expectedState);
        change.Value.TimestampUtc.Should().Be(receivedAt);
    }
    [Fact]
    public void Smoke_Transitions_Pass_Previous_State_And_Suppress_Repeats()
    {
        var changes = new System.Collections.Generic.List<ValueChange<XiaomiSmokeSensorGuard.SmokeState>>();
        _smokeAlarm.OnSmokeChangeAsync += change => { changes.Add(change); return Task.CompletedTask; };
        var receivedAt = new DateTime(2026, 11, 28, 12, 34, 56, DateTimeKind.Utc);
        MessageReception.Run(receivedAt, () =>
        {
            foreach (var data in new[] { "00", "00", "01", "01", "00" })
                _smokeAlarm.ParseData(SetupBleAsyncEventParams(4117, data).ToString());
        });
        changes.Should().Equal(
            new ValueChange<XiaomiSmokeSensorGuard.SmokeState>(
                XiaomiSmokeSensorGuard.SmokeState.Unknown, XiaomiSmokeSensorGuard.SmokeState.NoSmokeDetected, receivedAt),
            new ValueChange<XiaomiSmokeSensorGuard.SmokeState>(
                XiaomiSmokeSensorGuard.SmokeState.NoSmokeDetected, XiaomiSmokeSensorGuard.SmokeState.SmokeDetected, receivedAt),
            new ValueChange<XiaomiSmokeSensorGuard.SmokeState>(
                XiaomiSmokeSensorGuard.SmokeState.SmokeDetected, XiaomiSmokeSensorGuard.SmokeState.NoSmokeDetected, receivedAt));
        _smokeAlarm.Smoke.Should().Be(XiaomiSmokeSensorGuard.SmokeState.NoSmokeDetected);
    }

    [Fact]
    public void Battery_Reports_Are_Independent_Of_Smoke_And_Keep_Repeats()
    {
        var changes = new System.Collections.Generic.List<ValueChange<byte>>();
        _smokeAlarm.ToString().Should().Contain("BatteryPercent: Unknown");
        _smokeAlarm.ParseData(SetupBleAsyncEventParams(4117, "01").ToString());
        _smokeAlarm.ToString().Should().Contain("BatteryPercent: Unknown");
        _smokeAlarm.OnBatteryPercentChangeAsync += change => { changes.Add(change); return Task.CompletedTask; };
        var receivedAt = new DateTime(2026, 11, 28, 12, 34, 56, DateTimeKind.Utc);
        MessageReception.Run(receivedAt, () =>
        {
            foreach (var data in new[] { "00", "64", "64" })
                _smokeAlarm.ParseData(SetupBleAsyncEventParams(4106, data).ToString());
        });
        changes.Should().Equal(
            new ValueChange<byte>(0, 0, receivedAt),
            new ValueChange<byte>(0, 100, receivedAt),
            new ValueChange<byte>(100, 100, receivedAt));
        _smokeAlarm.BatteryPercent.Should().Be(100);
        _smokeAlarm.ToString().Should().Contain("BatteryPercent: 100%");
        _smokeAlarm.Smoke.Should().Be(XiaomiSmokeSensorGuard.SmokeState.SmokeDetected);
    }

    [Theory]
    [InlineData(4117)]
    [InlineData(4106)]
    public void Invalid_Length_Does_Not_Update_State(int eid)
    {
        var before = _smokeAlarm.ToString();
        System.Action parse = () => _smokeAlarm.ParseData(SetupBleAsyncEventParams(eid, "0001").ToString());
        parse.Should().NotThrow();
        _loggerFactory.Entries.Should().Contain(entry => entry.Level == Microsoft.Extensions.Logging.LogLevel.Warning && entry.Message.Contains(eid.ToString()));
        _smokeAlarm.ToString().Should().Be(before);
    }

    [Fact]
    public void Unknown_Hex_State_Produces_Unknown()
    {
        _smokeAlarm.ParseData(SetupBleAsyncEventParams(4117, "01").ToString());
        _smokeAlarm.ParseData(SetupBleAsyncEventParams(4117, "FF").ToString());
        _smokeAlarm.Smoke.Should().Be(XiaomiSmokeSensorGuard.SmokeState.Unknown);
    }
}
