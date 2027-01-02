using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiHomeLib.Devices;
using MiHomeLib.Helpers;
using MiHomeLib.MqttGateway.Discovery;
using MiHomeLib.Protocols;

namespace MiHomeLib.MqttGateway;

public abstract partial class MqttGatewayBase
{
    /// <summary>Discovers sub-devices, or stops waiting when the supplied token is canceled.</summary>
    /// <param name="cancellationToken">Token used to cancel the discovery.</param>
    public async Task DiscoverDevicesAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        using var discoveryCancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeToken, cancellationToken);
        var acquired = false;
        try
        {
            await _discoveryLock.WaitAsync(discoveryCancellation.Token).ConfigureAwait(false);
            acquired = true;
            Task unfinishedNotifications;
            Volatile.Write(ref _discoveryCancellation, discoveryCancellation);
            discoveryCancellation.Token.ThrowIfCancellationRequested();
            lock (_initializationLock)
            {
                _buffer.Begin();
                unfinishedNotifications = Task.WhenAll(_discoveryNotifications.Values);
            }
            // The subscription and the found devices are kept for the gateway lifetime, so a repeated
            // discovery neither doubles every incoming message nor fails on devices it already knows
            if (!_subscribed)
            {
                _mqttTransport.OnMessageReceived += OnMqttMessageReceived;
                _subscribed = true;
                _host.StartAvailabilityLoop(_lifetimeToken, static () => { });
            }

            await EnsureConnectedAsync(discoveryCancellation.Token).ConfigureAwait(false);
            await WaitForDiscoveryWorkAsync(unfinishedNotifications, discoveryCancellation.Token).ConfigureAwait(false);
            _missingDevices.Clear();
            await DiscoverZigbeeDevices().ConfigureAwait(false);
            _buffer.ThrowIfFailed();
            discoveryCancellation.Token.ThrowIfCancellationRequested();
            await DiscoverBleAndMeshDevices().ConfigureAwait(false);
            _buffer.ThrowIfFailed();
            discoveryCancellation.Token.ThrowIfCancellationRequested();
            await RemoveMissingDevicesAsync(discoveryCancellation.Token).ConfigureAwait(false);
            Volatile.Write(ref _discoveredOnce, true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (OperationCanceledException) when (IsDisposed)
        {
            // The gateway was disposed during discovery; the caller did not ask for cancellation.
            throw new ObjectDisposedException(GetType().Name);
        }
        finally
        {
            if (acquired)
            {
                lock (_initializationLock) ClearInitializationBuffers();
                Volatile.Write(ref _discoveryCancellation, null);
                _discoveryLock.Release();
            }
        }
    }

    private protected virtual async Task DiscoverZigbeeDevices()
    {
        var reads = new PropertyReads("the device is added without them and gets its values with its next report");
        var cancellationToken = GetDiscoveryToken();
        var zigbeeDeviceList = await _devicesDiscoverer.DiscoverZigBeeDevicesAsync(cancellationToken).ConfigureAwait(false);
        RememberMissingDevices(DeviceProtocol.LumiMqtt, zigbeeDeviceList.Select(device => device.Did));

        if (zigbeeDeviceList.Count == 0)
        {
            Logger.LogWarning("Gateway '{Ip}' has no connected zigbee devices", _miioTransport.Ip);
            return;
        }

        lock (_initializationLock)
        {
            foreach (var device in zigbeeDeviceList)
                if (!IsKnownDevice(device.Did) && ProtocolDeviceRegistry.IsSupported(DeviceProtocol.LumiMqtt, device.Model))
                    _buffer.Confirm(device.Did);
        }
        foreach (var device in zigbeeDeviceList)
        {
            var model = device.Model;
            var did = device.Did;
            if (IsKnownDevice(did)) continue; // already discovered by a previous run

            if (!ProtocolDeviceRegistry.TryCreate(
                DeviceProtocol.LumiMqtt, model, did, 0, LoggerFactory, out var mihomeDevice))
            {
                MiHomeMetrics.RecordMessageDropped("Mqtt", "unsupported_model");
                IgnoreUnknownDevice(did);
                Logger.LogWarning("Device '{Model}' is not supported yet. Please contribute to support", model);
                continue;
            }

            Logger.LogInformation("Device '{Model}' with did '{Did}' has been discovered", model, did);

            if (mihomeDevice is not ProtocolMappedDeviceBase mappedDevice)
                throw new InvalidOperationException($"Device model '{model}' has no protocol mapping.");
            if (mihomeDevice is IProtocolMappedManageableDevice manageableDevice)
                manageableDevice.SetMqttTransport(_mqttTransport);
            var props = mappedDevice.GetInitialPropertyNames();
            try
            {
                if (props.Length > 0)
                    await ReadInitialDevicePropertiesAsync(did, props, mappedDevice.SetInitialProperty, reads,
                        _buffer.ThrowIfFailed, cancellationToken).ConfigureAwait(false);
                _buffer.ThrowIfFailed();
            }
            catch (Exception failure)
            {
                ResourceCleanup.PreserveFailure(failure, mihomeDevice.Dispose);
                throw;
            }

            mihomeDevice.EventSink = RaiseDeviceEventAsync;
            mihomeDevice.MarkAdded(MessageReception.UtcNow);
            await NotifyAndReplayReportsAsync(mihomeDevice, cancellationToken).ConfigureAwait(false);
        }
    }

    private Task NotifyAndReplayReportsAsync(GatewaySubDeviceBase device, CancellationToken cancellationToken)
    {
        Task work;
        lock (_initializationLock)
        {
            _buffer.Confirm(device.DeviceId);
            device.EventOwner = this;
            _devices.Add(device.DeviceId, device, _lifetimeToken);
            var handlers = OnDeviceDiscoveredAsync;
            work = _host.EventTasks.Run(() => Task.Run(() => NotifyAndReplayAsync(device, handlers)));
            _discoveryNotifications.Add(device.DeviceId, work);
        }
        return WaitForDiscoveryWorkAsync(work, cancellationToken);
    }

    private async Task NotifyAndReplayAsync(GatewaySubDeviceBase device, Func<GatewaySubDeviceBase, Task> handlers)
    {
        try
        {
            if (!_lifetimeToken.IsCancellationRequested)
                await AsyncEvents.InvokeAsync(handlers, handler => handler(device),
                    exception => Logger.LogError(exception, "Device discovery subscriber failed."), this).ConfigureAwait(false);
        }
        finally
        {
            lock (_initializationLock)
            {
                try { _buffer.ReplayAndRemove(device.DeviceId, _lifetimeToken); }
                finally { _discoveryNotifications.Remove(device.DeviceId); }
            }
        }
    }

    private async Task WaitForDiscoveryWorkAsync(Task work, CancellationToken cancellationToken)
    {
        var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = cancellationToken.Register(() => cancelled.TrySetResult(true));
        await Task.WhenAny(work, _buffer.Failure, cancelled.Task).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        _buffer.ThrowIfFailed();
        await work.ConfigureAwait(false);
    }

    private void ClearInitializationBuffers() =>
        _buffer.End(did => !_lifetimeToken.IsCancellationRequested && _discoveryNotifications.ContainsKey(did));

    private CancellationToken GetDiscoveryToken() =>
        Volatile.Read(ref _discoveryCancellation)?.Token ?? _lifetimeToken;

    private async Task ReadInitialDevicePropertiesAsync(string did, string[] properties, Action<string, JsonNode> setProperty,
        PropertyReads reads, Action throwIfFailed, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        object[] request = [did, .. properties];
        var response = await SendPropertyRequestAsync(did, request, reads, cancellationToken).ConfigureAwait(false);
        if (response is null) return;

        if (!IsSuccessfulMiioResponse(response))
        {
            Logger.LogError("Device '{Did}' is not responding on get_device_prop [{Properties}] or doesn't support miio protocol",
                did, string.Join(", ", properties));
            return;
        }

        if (TryGetMiioResultArray(response, out var results) && results.Count == properties.Length)
        {
            for (var i = 0; i < properties.Length; i++) ApplyProperty(properties[i], results[i]!);
            return;
        }

        Logger.LogWarning(
            "Device '{Did}' did not return all requested properties in one response; retrying properties individually",
            did);

        for (var i = 0; i < properties.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throwIfFailed();
            response = await SendPropertyRequestAsync(did, [did, properties[i]], reads, cancellationToken).ConfigureAwait(false);
            if (response is not null && TryGetMiioResultArray(response, out results) && results.Count == 1)
            {
                ApplyProperty(properties[i], results[0]!);
            }
            else
            {
                Logger.LogWarning("Cannot get property '{Property}' for device did '{Did}'", properties[i], did);
            }
        }

        void ApplyProperty(string name, JsonNode value)
        {
            try { setProperty(name, value); }
            catch (Exception exception) when (exception is FormatException or OverflowException or InvalidOperationException or JsonException)
            {
                Logger.LogWarning("Invalid initial property '{Property}' for device '{Did}': {Reason}",
                    name, did, exception.Message);
            }
        }
    }

    // The transport repeats lost requests itself, one call is enough. A device whose properties cannot be read
    // is still added: its values arrive with its next report, one silent device must not stop the discovery
    // null when the gateway did not answer
    private async Task<JsonNode?> SendPropertyRequestAsync(string did, object[] parameters, PropertyReads reads, CancellationToken cancellationToken)
    {
        if (reads.Timeouts >= MAX_INITIAL_READ_TIMEOUTS) return null;
        try
        {
            var response = await RequestArrayAsync("get_device_prop", cancellationToken, parameters).ConfigureAwait(false);
            reads.Timeouts = 0;
            return JsonNode.Parse(response);
        }
        catch (TimeoutException e)
        {
            reads.Timeouts++;
            Logger.LogWarning(
                "Gateway did not answer the request for the initial properties of device '{Did}', {Consequence}. {Reason}",
                did, reads.Consequence, e.Message);
            if (reads.Timeouts == MAX_INITIAL_READ_TIMEOUTS)
                Logger.LogWarning("Gateway '{Ip}' did not answer {Count} property requests in a row; the remaining devices are not asked and " +
                    "get their values with their next reports", _miioTransport.Ip, MAX_INITIAL_READ_TIMEOUTS);
            return null;
        }
    }

    private static bool IsSuccessfulMiioResponse(JsonNode response) =>
        response is JsonObject responseObject &&
        !responseObject.ContainsKey("error") &&
        responseObject.TryGetPropertyValue("code", out var codeNode) &&
        codeNode is JsonValue codeValue &&
        codeValue.TryGetValue<int>(out var code) &&
        code == 0;

    private static bool TryGetMiioResultArray(JsonNode response, [NotNullWhen(true)] out JsonArray? results)
    {
        results = null;
        if (!IsSuccessfulMiioResponse(response) ||
            response is not JsonObject responseObject ||
            !responseObject.TryGetPropertyValue("result", out var resultNode) ||
            resultNode is not JsonArray resultArray ||
            resultArray.Any(value => value is null))
            return false;

        results = resultArray;
        return true;
    }

    private protected virtual async Task DiscoverBleAndMeshDevices()
    {
        var cancellationToken = GetDiscoveryToken();
        var ble = await _devicesDiscoverer.DiscoverBleDevicesAsync(cancellationToken).ConfigureAwait(false);
        RememberMissingDevices(DeviceProtocol.LumiBle, ble.Select(device => device.Did));
        var mesh = await _devicesDiscoverer.DiscoverMeshDevicesAsync(cancellationToken).ConfigureAwait(false);
        RememberMissingDevices(DeviceProtocol.LumiMesh, mesh.Select(device => device.Did));
        lock (_initializationLock)
        {
            foreach (var device in ble)
                if (!IsKnownDevice(device.Did) && ProtocolDeviceRegistry.IsSupported(DeviceProtocol.LumiBle, device.Pdid))
                    _buffer.Confirm(device.Did);
            foreach (var device in mesh)
                if (!IsKnownDevice(device.Did) && ProtocolDeviceRegistry.IsSupported(DeviceProtocol.LumiMesh, device.Pdid))
                    _buffer.Confirm(device.Did);
            _buffer.FinishConfirmation();
        }
        await DiscoverBleDevices(ble, cancellationToken).ConfigureAwait(false);
        await DiscoverMeshDevices(mesh, cancellationToken).ConfigureAwait(false);
    }

    private Task DiscoverBleDevices(List<BleDeviceInfo> devices, CancellationToken cancellationToken) =>
        AddBluetoothDevicesAsync(devices.Select(device => (device.Did, device.Pdid, device.Mac)), "Device",
            (string did, int pdid, [NotNullWhen(true)] out GatewaySubDeviceBase? device) =>
                ProtocolDeviceRegistry.TryCreateBle(pdid, did, LoggerFactory, out device),
            (device, mac) => ((IProtocolMappedBleDevice)device).SetMacAddress(DecodeBleMacAddress(mac)), cancellationToken);

    private Task DiscoverMeshDevices(List<MeshDeviceInfo> devices, CancellationToken cancellationToken) =>
        AddBluetoothDevicesAsync(devices.Select(device => (device.Did, device.Pdid, device.Mac)), "Mesh device",
            (string did, int pdid, [NotNullWhen(true)] out GatewaySubDeviceBase? device) =>
                ProtocolDeviceRegistry.TryCreateMesh(pdid, did, LoggerFactory, out device),
            (device, mac) =>
            {
                // mesh_device_v3 stores MAC already as aa:bb:cc:dd:ee:ff, unlike gateway_authed_table
                var meshDevice = (IProtocolMappedMeshDevice)device;
                meshDevice.SetMacAddress(mac);
                meshDevice.SetMqttTransport(_mqttTransport);
            }, cancellationToken);

    private delegate bool CreateBluetoothDevice(string did, int pdid, [NotNullWhen(true)] out GatewaySubDeviceBase? device);

    private async Task AddBluetoothDevicesAsync(IEnumerable<(string Did, int Pdid, string Mac)> devices, string kind,
        CreateBluetoothDevice create, Action<GatewaySubDeviceBase, string> configure, CancellationToken cancellationToken)
    {
        foreach (var (did, pdid, mac) in devices)
        {
            _buffer.ThrowIfFailed();
            cancellationToken.ThrowIfCancellationRequested();
            if (IsKnownDevice(did)) continue;

            if (!create(did, pdid, out var device))
            {
                MiHomeMetrics.RecordMessageDropped("Mqtt", "unsupported_model");
                IgnoreUnknownDevice(did);
                Logger.LogWarning("{Kind} with pdid '{Pdid}' is not supported yet. Please contribute to support.", kind, pdid);
                continue;
            }

            try
            {
                configure(device, mac);
            }
            catch (Exception exception) when (exception is FormatException or ArgumentException or InvalidDataException)
            {
                device.Dispose();
                Logger.LogWarning("Skipping device '{Did}' during discovery: {Reason}", did, exception.Message);
                MiHomeMetrics.RecordMessageDropped("Mqtt", "invalid_discovery_row");
                continue;
            }
            device.EventSink = RaiseDeviceEventAsync;
            device.MarkAdded(MessageReception.UtcNow);
            Logger.LogInformation("{Kind} '{Model}' with did '{Did}' has been successfully discovered", kind, device.GetType().Name, did);
            await NotifyAndReplayReportsAsync(device, cancellationToken).ConfigureAwait(false);
        }
    }
    internal string DecodeMacAddress(string mac) => DecodeBleMacAddress(mac);

    private static string DecodeBleMacAddress(string mac)
    {
        if (mac is null) throw new ArgumentNullException(nameof(mac));
        if (mac.Length != 12 || mac.Any(character => !Uri.IsHexDigit(character)))
            throw new FormatException("Encoded BLE MAC address must contain exactly 12 hexadecimal characters.");
        var chunks = Enumerable
            .Range(0, mac.Length / 2)
            .Select(i => mac.Substring(i * 2, 2))
            .Reverse();

        return string.Join(":", chunks);
    }
}
