using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiHomeLib.Devices;

namespace MiHomeLib.Helpers;

internal sealed class GatewayDeviceHost(object owner, ILogger logger)
{
    internal GatewayDevices Devices { get; } = new();
    internal EventTaskTracker EventTasks { get; } = new();
    internal Func<DateTime> UtcNow { get; set; } = () => MonotonicTime.UtcNow;
    internal TimeSpan AvailabilityCheckInterval { get; set; } = TimeSpan.FromMinutes(1);
    internal Task AvailabilityLoop { get; private set; } = Task.CompletedTask;

    internal IReadOnlyList<GatewaySubDeviceBase> GetDevices() => Devices.ToList();

    internal T? Get<T>(string id) where T : GatewaySubDeviceBase => Devices.Get<T>(id);

    internal void CheckDeviceAvailability()
    {
        foreach (var device in Devices.ToList())
        {
            try { device.CheckAvailability(UtcNow()); }
            catch (Exception exception)
            {
                logger.LogError(exception, "Failed to check availability for device '{DeviceId}'.", device.DeviceId);
            }
        }
    }

    internal void StartAvailabilityLoop(CancellationToken cancellationToken, Action onTick) =>
        AvailabilityLoop = Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    await Task.Delay(AvailabilityCheckInterval, cancellationToken).ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                    CheckDeviceAvailability();
                    onTick();
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        });

    internal Task RaiseDeviceEventAsync(Func<DeviceEvent, Task> handlers, DeviceEvent deviceEvent) =>
        EventTasks.Run(() => AsyncEvents.InvokeAsync(handlers, handler => handler(deviceEvent),
            exception => logger.LogError(exception, "Device event subscriber failed."), owner));

    internal Task WaitForEventsAsync(IReadOnlyList<GatewaySubDeviceBase> devicesBeforeDispose, ILogger disposalLogger)
    {
        if (AsyncEvents.IsInsideEventHandlerFor(owner)) return Task.CompletedTask;
        return WaitForTasksAsync(new[] { EventTasks.WhenCompleted() }
            .Concat(devicesBeforeDispose.Select(device => device.WhenEventsCompleted())), disposalLogger);
    }

    internal static async Task WaitForTasksAsync(IEnumerable<Task> tasks, ILogger logger)
    {
        try { await Task.WhenAll(tasks).ConfigureAwait(false); }
        catch (OperationCanceledException) { }
        catch (Exception exception) { logger.LogDebug(exception, "A gateway background task failed during disposal."); }
    }
}
