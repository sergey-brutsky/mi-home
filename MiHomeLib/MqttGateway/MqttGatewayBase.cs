using MiHomeLib.Helpers;
using MiHomeLib.Devices;
using MiHomeLib.Protocols;
using MiHomeLib.MqttGateway.Discovery;
using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Threading;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MiHomeLib.MiioDevices;
using MiHomeLib.MqttGateway.ActionProcessors;


namespace MiHomeLib.MqttGateway;

/// <summary>Base class for gateways that discover sub-devices and receive their reports over MQTT.</summary>
public abstract partial class MqttGatewayBase : MiotGenericDevice, IMiHomeGateway, IEventTaskTracker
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
