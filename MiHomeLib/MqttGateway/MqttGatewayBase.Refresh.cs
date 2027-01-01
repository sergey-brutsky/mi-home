using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiHomeLib.Helpers;
using MiHomeLib.Devices;
using MiHomeLib.Protocols;

namespace MiHomeLib.MqttGateway;

public abstract partial class MqttGatewayBase
{
    private const int MAX_AUTOMATIC_ATTEMPTS = 3;
    private const int MAX_TRACKED_UNKNOWN_DEVICES = 256;

    private bool _discoveredOnce;
    // Attempts made for every unknown did; guarded by _initializationLock.
    private readonly Dictionary<string, int> _unknownDevices = new(StringComparer.Ordinal);
    private bool _automaticDiscoveryScheduled;
    private DateTime? _lastAutomaticDiscoveryUtc;

    internal bool DiscoverNewDevices { get; init; } = true;
    internal TimeSpan AutomaticDiscoveryInterval { get; set; } = TimeSpan.FromMinutes(5);
    // The gateway writes a new device to its files shortly after the pairing.
    internal TimeSpan AutomaticDiscoveryDelay { get; set; } = TimeSpan.FromSeconds(10);

    // Called by the message processors under _initializationLock.
    private void OnUnknownDevice(string did)
    {
        if (!DiscoverNewDevices || !Volatile.Read(ref _discoveredOnce) || did == _did || did == "lumi.0") return;
        if (!_unknownDevices.TryGetValue(did, out var attempts))
        {
            if (_unknownDevices.Count >= MAX_TRACKED_UNKNOWN_DEVICES) return;
            _unknownDevices.Add(did, 0);
        }
        if (attempts >= MAX_AUTOMATIC_ATTEMPTS || _automaticDiscoveryScheduled) return;
        if (_lastAutomaticDiscoveryUtc is { } last && MonotonicTime.UtcNow - last < AutomaticDiscoveryInterval) return;

        _automaticDiscoveryScheduled = true;
        _ = _host.EventTasks.Run(() => Task.Run(DiscoverNewDevicesAsync));
    }

    // An unsupported device keeps sending reports; a discovery cannot help it.
    private void IgnoreUnknownDevice(string did)
    {
        lock (_initializationLock)
            if (_unknownDevices.ContainsKey(did) || _unknownDevices.Count < MAX_TRACKED_UNKNOWN_DEVICES)
                _unknownDevices[did] = MAX_AUTOMATIC_ATTEMPTS;
    }

    private async Task DiscoverNewDevicesAsync()
    {
        try
        {
            await Task.Delay(AutomaticDiscoveryDelay, _lifetimeToken).ConfigureAwait(false);
            lock (_initializationLock)
                foreach (var did in _unknownDevices.Keys.ToArray())
                    if (_unknownDevices[did] < MAX_AUTOMATIC_ATTEMPTS) _unknownDevices[did]++;
            Logger.LogInformation("A report came from an unknown device, repeating the discovery.");
            await DiscoverDevicesAsync(_lifetimeToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_lifetimeToken.IsCancellationRequested) { }
        catch (ObjectDisposedException) when (_lifetimeToken.IsCancellationRequested) { }
        catch (Exception exception)
        {
            Logger.LogWarning(exception, "The automatic discovery of new devices failed.");
        }
        finally
        {
            lock (_initializationLock)
            {
                foreach (var did in _unknownDevices.Keys.ToArray())
                    if (IsKnownDevice(did)) _unknownDevices.Remove(did);
                _lastAutomaticDiscoveryUtc = MonotonicTime.UtcNow;
                _automaticDiscoveryScheduled = false;
            }
        }
    }

    // Used only by the discovery that holds _discoveryLock.
    private readonly List<(GatewaySubDeviceBase Device, DateTime? LastMessage)> _missingDevices = [];
    internal TimeSpan RemovalConfirmationDelay { get; set; } = TimeSpan.FromSeconds(2);

    private void RememberMissingDevices(DeviceProtocol protocol, IEnumerable<string> listed)
    {
        var dids = new HashSet<string>(listed, StringComparer.Ordinal);
        foreach (var device in _devices.ToList().OfType<ProtocolMappedDeviceBase>())
            if (device.IsInitializedFor(protocol) && !dids.Contains(device.DeviceId))
                _missingDevices.Add((device, device.LastTimeMessageReceived));
    }

    // One list may have been read while the gateway was rewriting it, so a device is removed after two of them.
    private async Task RemoveMissingDevicesAsync(CancellationToken cancellationToken)
    {
        if (_missingDevices.Count == 0) return;
        await Task.Delay(RemovalConfirmationDelay, cancellationToken).ConfigureAwait(false);

        var listed = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            if (Missing(DeviceProtocol.LumiMqtt))
                listed.UnionWith((await _devicesDiscoverer.DiscoverZigBeeDevicesAsync(cancellationToken).ConfigureAwait(false)).Select(device => device.Did));
            if (Missing(DeviceProtocol.LumiBle) || Missing(DeviceProtocol.LumiMesh))
            {
                listed.UnionWith((await _devicesDiscoverer.DiscoverBleDevicesAsync(cancellationToken).ConfigureAwait(false)).Select(device => device.Did));
                listed.UnionWith((await _devicesDiscoverer.DiscoverMeshDevicesAsync(cancellationToken).ConfigureAwait(false)).Select(device => device.Did));
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The devices themselves have been discovered, so the discovery does not fail.
            Logger.LogWarning(exception, "Could not read the device list again, no device is removed.");
            return;
        }

        foreach (var (device, lastMessage) in _missingDevices)
        {
            if (listed.Contains(device.DeviceId)) continue;
            lock (_initializationLock)
            {
                // A device that has just sent a report is still paired, whatever the list says.
                if (device.LastTimeMessageReceived != lastMessage || !_devices.Remove(device)) continue;
            }
            Logger.LogInformation("Device '{Did}' is no longer paired with the gateway and has been removed.", device.DeviceId);
            await _host.RaiseDeviceRemovedAsync(OnDeviceRemovedAsync, device)
                .CompletesWithinAsync(null, cancellationToken).ConfigureAwait(false);
        }

        bool Missing(DeviceProtocol protocol) =>
            _missingDevices.Any(item => ((ProtocolMappedDeviceBase)item.Device).IsInitializedFor(protocol));
    }

    private int _refreshing;
    private int _refreshRequested;

    // Timeouts in a row within one discovery or one refresh.
    private sealed class PropertyReads(string consequence)
    {
        public string Consequence { get; } = consequence;
        public int Timeouts { get; set; }
    }

    // Reports sent while the connection was down are lost, so the values the gateway can return are read again.
    private void StartStateRefresh()
    {
        Volatile.Write(ref _refreshRequested, 1);
        if (Interlocked.CompareExchange(ref _refreshing, 1, 0) != 0) return;
        _ = _host.EventTasks.Run(() => Task.Run(RefreshLoopAsync));
    }

    private async Task RefreshLoopAsync()
    {
        do
        {
            try
            {
                while (Interlocked.Exchange(ref _refreshRequested, 0) == 1)
                    await RefreshDevicesAsync(_lifetimeToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (_lifetimeToken.IsCancellationRequested) { return; }
            catch (ObjectDisposedException) when (_lifetimeToken.IsCancellationRequested) { return; }
            catch (Exception exception)
            {
                Logger.LogWarning(exception, "Could not read the state of devices after the MQTT connection was restored.");
            }
            finally { Volatile.Write(ref _refreshing, 0); }
        }
        // A request made between the last check and the release above must not be lost.
        while (Volatile.Read(ref _refreshRequested) == 1 && Interlocked.CompareExchange(ref _refreshing, 1, 0) == 0);
    }

    private async Task RefreshDevicesAsync(CancellationToken cancellationToken)
    {
        var reads = new PropertyReads("its values are updated by its next report");
        foreach (var device in _devices.ToList().OfType<ProtocolMappedDeviceBase>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (reads.Timeouts >= MAX_INITIAL_READ_TIMEOUTS) return;
            if (!device.IsInitializedFor(DeviceProtocol.LumiMqtt)) continue;
            var properties = device.GetInitialPropertyNames();
            if (properties.Length == 0) continue;

            var lastMessage = device.LastTimeMessageReceived;
            await ReadInitialDevicePropertiesAsync(device.DeviceId, properties, Apply, reads, static () => { }, cancellationToken)
                .ConfigureAwait(false);

            void Apply(string name, JsonNode value)
            {
                lock (_initializationLock)
                {
                    // A report that came during the request is newer than the answer.
                    if (_lifetimeToken.IsCancellationRequested || device.LastTimeMessageReceived != lastMessage ||
                        _discoveryNotifications.ContainsKey(device.DeviceId) ||
                        !_devices.TryGet(device.DeviceId, out var current) || !ReferenceEquals(current, device)) return;
                    device.RefreshProperty(name, value);
                }
            }
        }
    }
}
