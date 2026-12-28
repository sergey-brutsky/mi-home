using System;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using MiHomeLib.Devices;
using MiHomeLib.Helpers;
using MiHomeLib.Protocols;
using Xunit;

namespace MiHomeUnitTests.Helpers;

public sealed class MonotonicTimeTests
{
    [Fact]
    public void UtcNow_Does_Not_Go_Back_And_Stays_Close_To_The_System_Clock()
    {
        var previous = MonotonicTime.UtcNow;
        for (var i = 0; i < 1000; i++)
        {
            var current = MonotonicTime.UtcNow;
            current.Should().BeOnOrAfter(previous);
            previous = current;
        }

        (MonotonicTime.UtcNow - DateTime.UtcNow).Duration().Should().BeLessThan(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void Wall_Clock_Time_Is_Shifted_By_A_Clock_Change()
    {
        var monotonicNow = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var wallNow = monotonicNow.AddDays(1);
        var received = wallNow.AddMinutes(-5);

        MonotonicTime.FromWallClock(received, wallNow, monotonicNow).Should().Be(received.AddDays(-1));
    }

    [Fact]
    public void Wall_Clock_Time_Is_Unchanged_Within_The_Tolerance()
    {
        var monotonicNow = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var wallNow = monotonicNow.AddMilliseconds(500);
        var received = wallNow.AddMinutes(-5);

        MonotonicTime.FromWallClock(received, wallNow, monotonicNow).Should().Be(received);
    }

    [Fact]
    public async Task Device_Availability_Is_Checked_On_The_Monotonic_Scale_After_A_Clock_Change()
    {
        using var device = new XiaomiTemperatureHumiditySensor("clock-jump-sensor", 0, NullLoggerFactory.Instance);
        device.InitializeProtocol(DeviceProtocol.LumiMqtt, XiaomiTemperatureHumiditySensor.LUMI_MQTT_MODEL);
        device.AvailabilityTimeout.Should().Be(TimeSpan.FromHours(3));
        // The system clock was set one day ahead of the monotonic clock, e.g. by NTP after boot.
        device.ToMonotonicTime = wall => wall.AddDays(-1);
        var changed = new TaskCompletionSource<ValueChange<bool>>(TaskCreationOptions.RunContinuationsAsynchronously);
        device.OnAvailabilityChangedAsync += change =>
        {
            changed.TrySetResult(change);
            return Task.CompletedTask;
        };
        var received = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);

        device.MarkMessageReceived(received);
        device.CheckAvailability(received.AddDays(-1).AddHours(4));

        device.IsAvailable.Should().BeFalse();
        (await changed.Task.WaitAsync(TimeSpan.FromSeconds(5))).Current.Should().BeFalse();
        device.LastTimeMessageReceived.Should().Be(received);
    }
}
