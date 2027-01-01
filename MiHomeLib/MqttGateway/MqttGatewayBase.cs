using MiHomeLib.Helpers;
using MiHomeLib.Devices;
using MiHomeLib.Protocols;
using MiHomeLib.MqttGateway.Discovery;
using System;
using System.Globalization;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Threading;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MiHomeLib.MiioDevices;
using MiHomeLib.MqttGateway.ActionProcessors;


namespace MiHomeLib.MqttGateway;

/// <summary>Base class for gateways that discover sub-devices and receive their reports over MQTT.</summary>
public abstract partial class MqttGatewayBase : MiotGenericDevice, IDisposable, IAsyncDisposable, IEventTaskTracker
{

    /// <summary>
    /// Factory the gateway was created with, also used by all its devices
    /// </summary>
    private protected ILoggerFactory LoggerFactory { get; }

    private protected IDevicesDiscoverer _devicesDiscoverer;
    private readonly IMqttTransport _mqttTransport;
    private readonly Dictionary<string, IActionProcessor> _supportedActionProcessors;
    private readonly FirstOccurrences _unsupportedTopics = new();
    private readonly FirstOccurrences _unknownActions = new();
    private readonly GatewayDeviceHost _host;
    private readonly GatewayDevices _devices;
    private bool _subscribed;
    private readonly object _initializationLock = new();
    private readonly DiscoveryMessageBuffer _buffer = new();
    private readonly Dictionary<string, Task> _discoveryNotifications = new();
    internal int InitializingDeviceCount
    {
        get { lock (_initializationLock) return _buffer.Count; }
    }
    internal int MaxInitializationMessages { get => _buffer.MaxMessages; set => _buffer.MaxMessages = value; }
    internal int MaxInitializationBytes { get => _buffer.MaxBytes; set => _buffer.MaxBytes = value; }
    private readonly SemaphoreSlim _discoveryLock = new(1, 1);
    // The gateway answers these requests. Consecutive timeouts suggest that its miIO port is unreachable.
    private const int MAX_INITIAL_READ_TIMEOUTS = 3;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly CancellationToken _lifetimeToken;
    private CancellationTokenSource? _discoveryCancellation;
    private int _disposed;
    internal Func<DateTime> UtcNow { get => _host.UtcNow; set => _host.UtcNow = value; }
    internal TimeSpan AvailabilityCheckInterval
    {
        get => _host.AvailabilityCheckInterval;
        set => _host.AvailabilityCheckInterval = value;
    }
    /// <summary>Raised when a new sub-device is added during discovery.</summary>
    public event Func<GatewaySubDeviceBase, Task> OnDeviceDiscoveredAsync = (_) => Task.CompletedTask;

    /// <summary>
    /// Raised when a repeated discovery finds that the device is no longer paired with the gateway. The device is not in
    /// <see cref="GetDevices"/> any more and is disposed after the handlers return; if it is paired again,
    /// <see cref="OnDeviceDiscoveredAsync"/> passes a new object.
    /// </summary>
    public event Func<GatewaySubDeviceBase, Task> OnDeviceRemovedAsync = _ => Task.CompletedTask;
    /// <summary>
    /// Raised for every event of every sub-device after it has been discovered.
    /// Handlers of the device itself and of this event run concurrently.
    /// </summary>
    public event Func<DeviceEvent, Task> OnDeviceEventAsync = _ => Task.CompletedTask;
    /// <summary>Raised when the MQTT connection to the gateway is lost; the library reconnects by itself</summary>
    public event Func<Task> OnConnectionLostAsync = () => Task.CompletedTask;
    /// <summary>Raised when the MQTT connection to the gateway is restored after a loss</summary>
    public event Func<Task> OnConnectionRestoredAsync = () => Task.CompletedTask;
    private protected static readonly string _zigbeeCommandsTopic = "zigbee/recv";
    private protected static readonly string[] _zigbeeTopics = ["zigbee/send"];
    private protected static readonly string[] _bleTopics = ["central/report"];
    private protected MqttGatewayBase(string did, IMiioTransport miioTransport, IMqttTransport mqttTransport, IDevicesDiscoverer devicesDiscoverer)
        : this(did, miioTransport, mqttTransport, devicesDiscoverer, null) { }

    /// <param name="loggerFactory">Used by the gateway and all its devices; null takes the factory set by SetLoggerFactory</param>
    /// <param name="devicesDiscoverer">Gateway device discovery provider.</param>
    /// <param name="did">Gateway device identifier.</param>
    /// <param name="miioTransport">Transport for miIO commands.</param>
    /// <param name="mqttTransport">Transport for MQTT messages.</param>
    private protected MqttGatewayBase(string did, IMiioTransport miioTransport, IMqttTransport mqttTransport, IDevicesDiscoverer devicesDiscoverer, ILoggerFactory? loggerFactory) : base(did, miioTransport, loggerFactory)
    {
        _lifetimeToken = _lifetime.Token;
        LoggerFactory = ResolveLoggerFactory(loggerFactory);
        _host = new GatewayDeviceHost(this, Logger);
        _devices = _host.Devices;

        _supportedActionProcessors = new()
        {
            { MqttActionProcessor.Report, MqttActionProcessor.Create(MqttActionProcessor.Report, _devices, LoggerFactory, OnUnknownDevice) },
            { MqttActionProcessor.Heartbeat, MqttActionProcessor.Create(MqttActionProcessor.Heartbeat, _devices, LoggerFactory, OnUnknownDevice) },
            { ZigbeeReadResponseCommandProcessor.ACTION, new ZigbeeReadResponseCommandProcessor(_devices, LoggerFactory) },
            { MqttActionProcessor.BleEvent, MqttActionProcessor.Create(MqttActionProcessor.BleEvent, _devices, LoggerFactory, OnUnknownDevice) },
            { MqttActionProcessor.EventOccurred, MqttActionProcessor.Create(MqttActionProcessor.EventOccurred, _devices, LoggerFactory, OnUnknownDevice) },
            { PropertiesChangedMethodProcessor.ACTION, new PropertiesChangedMethodProcessor(_devices, LoggerFactory, OnUnknownDevice) },
        };

        _mqttTransport = mqttTransport;
        _devicesDiscoverer = devicesDiscoverer;
        if (mqttTransport is IMqttConnectionEvents events)
        {
            events.ConnectionLost += OnMqttConnectionLost;
            events.ConnectionRestored += OnMqttConnectionRestored;
        }
    }

    private void OnMqttConnectionLost() =>
        _host.EventTasks.Run(() => AsyncEvents.InvokeAsync(OnConnectionLostAsync, handler => handler(),
            exception => Logger.LogError(exception, "Connection event subscriber failed."), this));

    private void OnMqttConnectionRestored()
    {
        _host.EventTasks.Run(() => AsyncEvents.InvokeAsync(OnConnectionRestoredAsync, handler => handler(),
            exception => Logger.LogError(exception, "Connection event subscriber failed."), this));
        StartStateRefresh();
    }

    private Task RaiseDeviceEventAsync(DeviceEvent deviceEvent) =>
        _host.RaiseDeviceEventAsync(OnDeviceEventAsync, deviceEvent);

    private void UnsubscribeConnectionEvents()
    {
        if (_mqttTransport is IMqttConnectionEvents events)
        {
            events.ConnectionLost -= OnMqttConnectionLost;
            events.ConnectionRestored -= OnMqttConnectionRestored;
        }
    }

    /// <summary>
    /// Connects to the gateway. The constructor makes no network requests; the connection is opened by this method
    /// or by the first call that needs it.
    /// </summary>
    /// <param name="cancellationToken">Token used to cancel the connection attempt.</param>
    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        try
        {
            await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && IsDisposed)
        {
            throw new ObjectDisposedException(GetType().Name);
        }
    }

    private bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    private void ThrowIfDisposed()
    {
        if (IsDisposed) throw new ObjectDisposedException(GetType().Name);
    }

    private async Task EnsureConnectedAsync(CancellationToken cancellationToken)
    {
        if (_mqttTransport is MqttTransport transport)
            await transport.EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);
    }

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

    private void OnMqttMessageReceived(string topic, string msg)
    {
        MiHomeMetrics.RecordMessageReceived("Mqtt");
        Logger.LogDebug("{Topic} --> {Message}", topic, msg);

        string actionField;

        switch (topic)
        {
            case var _ when _zigbeeTopics.Contains(topic):
                actionField = "cmd";
                break;
            case var _ when _bleTopics.Contains(topic):
                actionField = "method";
                break;
            default:
                MiHomeMetrics.RecordMessageDropped("Mqtt", "unsupported_topic");
                Logger.Log(_unsupportedTopics.LevelFor(topic), "Topic '{Topic}' is not supported. Please contribute to support.", topic);
                return;
        }

        if (!MqttJson.TryRead(() => JsonDocument.Parse(msg), Logger, topic, out var document)) return;
        using (document)
        {
            if (!MqttJson.TryRead(() => MqttJson.String(MqttJson.Object(document.RootElement).GetProperty(actionField)),
                    Logger, topic, out var action)) return;
            if (!_supportedActionProcessors.TryGetValue(action, out var processor))
            {
                if (action is "write_ack" or "write_rsp") return;
                MiHomeMetrics.RecordMessageDropped("Mqtt", "malformed");
                Logger.Log(_unknownActions.LevelFor(action), "Command/Method '{Action}' is unknown. Please contribute to support.", action);
                return;
            }

            // Discovery adds devices from the caller's thread while processors read them on the MQTT thread
            lock (_initializationLock)
            {
                if (_lifetimeToken.IsCancellationRequested) return;
                var root = document.RootElement;
                if (!_buffer.Active && _buffer.Count == 0)
                {
                    processor.ProcessMessage(root);
                    return;
                }

                if (processor is PropertiesChangedMethodProcessor properties)
                {
                    // A batch can include already-known devices alongside devices being discovered.
                    properties.ProcessMessage(root, (deviceId, property) =>
                        _buffer.DispatchOrBuffer(deviceId, property, item => properties.DispatchProperty(deviceId, item),
                            allowUnknown: !IsKnownDevice(deviceId)));
                    return;
                }

                if (!MqttJson.TryRead(() => processor.ReadDeviceId(root), Logger, action, out var did)) return;
                _buffer.DispatchOrBuffer(did, root, processor.ProcessMessage,
                    action != ZigbeeReadResponseCommandProcessor.ACTION && !IsKnownDevice(did), msg);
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



    /// <inheritdoc cref="SetAccidentalDeletionEnabledAsync"/>
    public async Task<bool> GetAccidentalDeletionEnabledAsync(CancellationToken cancellationToken = default) =>
        await ReadMiotValueAsync(7, 1, _did, raw => short.Parse(raw, CultureInfo.InvariantCulture), cancellationToken).ConfigureAwait(false) == 1;

    /// <param name="value">Whether accidental deletion protection is enabled.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    public Task SetAccidentalDeletionEnabledAsync(bool value, CancellationToken cancellationToken = default) =>
        SetMiotPropertyAsync(7, 1, _did!, value ? 1 : 0, cancellationToken);

    private protected static ILoggerFactory ResolveLoggerFactory(ILoggerFactory? loggerFactory) => MiHomeLogging.Resolve(loggerFactory);

    private protected static (IMiioTransport, IMqttTransport) CreateTransports(string ip, string token, int mqttPort,
        ILoggerFactory? loggerFactory, bool includeBle, TimeSpan? miioTimeout = null,
        IReadOnlyList<TimeSpan>? reconnectDelays = null, int miioPort = 54321) =>
        ResourceFactory.CreatePair<IMiioTransport, IMqttTransport>(
            () => ConnectionOptions.CreateMiio(ip, token, miioTimeout, miioPort),
            () => new MqttTransport(ip, mqttPort, includeBle ? [.. _zigbeeTopics, .. _bleTopics] : [.. _zigbeeTopics],
                _zigbeeCommandsTopic, ResolveLoggerFactory(loggerFactory), reconnectDelays: reconnectDelays));
    private bool IsKnownDevice(string did) => _devices.Contains(did);

    internal void CheckAvailability()
    {
        if (!_lifetimeToken.IsCancellationRequested) _host.CheckDeviceAvailability();
    }

    /// <summary>
    /// Sub-devices found so far
    /// </summary>
    public IReadOnlyList<GatewaySubDeviceBase> GetDevices() => _host.GetDevices();

    /// <summary>
    /// The sub-device with this id if it has been found and is of type <typeparamref name="T"/>, otherwise null
    /// </summary>
    public T? GetDeviceById<T>(string deviceId) where T : GatewaySubDeviceBase => _host.Get<T>(deviceId);

    /// <inheritdoc/>
    public override void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _host.EventTasks.Stop();
        ResourceCleanup.DisposeAll(
            _lifetime.Cancel,
            () => { lock (_initializationLock) ClearInitializationBuffers(); },
            () => _mqttTransport.OnMessageReceived -= OnMqttMessageReceived,
            UnsubscribeConnectionEvents,
            _devices.DisposeAll,
            _lifetime.Dispose,
            _mqttTransport.Dispose,
            () => base.Dispose());
    }

    /// <summary>
    /// Disposes the gateway and completes when its background work has stopped and running event handlers have returned;
    /// no event handler is invoked after this method completes. Called from inside an event handler of this gateway or
    /// one of its devices, it does not wait for handlers.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (_mqttTransport is MqttTransport transport)
            await transport.DisposeAsync().ConfigureAwait(false);
        Dispose();
        var devices = _host.GetDevices();
        var backgroundTasks = new List<Task> { _host.AvailabilityLoop };
        if (_mqttTransport is MqttTransport mqttTransport)
            backgroundTasks.Add(mqttTransport.Completion);
        await GatewayDeviceHost.WaitForTasksAsync(backgroundTasks, Logger).ConfigureAwait(false);
        await _host.WaitForEventsAsync(devices, Logger).ConfigureAwait(false);
    }

    EventTaskTracker IEventTaskTracker.EventTasks => _host.EventTasks;
}
