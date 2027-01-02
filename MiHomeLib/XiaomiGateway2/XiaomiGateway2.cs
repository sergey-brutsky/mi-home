using MiHomeLib.MiioDevices.Internal;
using MiHomeLib.Helpers;
using MiHomeLib.Devices;
using MiHomeLib.Protocols;
using System;
using System.Net;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MiHomeLib.MiioDevices;


namespace MiHomeLib.XiaomiGateway2;

/// <summary>
/// Xiaomi Gateway (CN) DGNWG02LM
/// </summary>
public sealed partial class XiaomiGateway2 : MiioDevice, IMiHomeGateway, IGateway2Writer, IEventTaskTracker
{
    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "DGNWG02LM";
    /// <summary>Model ID reported by the gateway.</summary>
    public const string MODEL = "lumi.gateway.v3";
    // The model the gateway reports itself with in the UDP protocol, next to its sub-devices
    private const string GATEWAY_SUB_DEVICE_MODEL = "gateway";

    /// <summary>
    /// Id of the gateway in its UDP protocol, known after the discovery
    /// </summary>
    public string? Sid { get; private set; }

    /// <summary>
    /// Illumination measured by the gateway, 0 until the first report
    /// </summary>
    public int Illumination { get; private set; }

    /// <summary>
    /// Current color and brightness of the gateway light as the gateway reports it: brightness &lt;&lt; 24 | r &lt;&lt; 16 | g &lt;&lt; 8 | b
    /// </summary>
    public int Rgb { get; private set; }

    /// <summary>Protocol version reported by the gateway.</summary>
    public string? ProtoVersion { get; private set; }

    /// <summary>
    /// IP address the gateway reports in its heartbeat
    /// </summary>
    public string? Ip { get; private set; }

    /// <summary>
    /// Raised on every report of the illumination, even if the value has not changed. The previous value is passed as an argument,
    /// the new one is in <see cref="Illumination"/>
    /// </summary>
    public event Func<ValueChange<int>, Task> OnIlluminationChangeAsync = _ => Task.CompletedTask;

    /// <summary>
    /// Raised on every report of the light color, even if the value has not changed. The previous value is passed as an argument,
    /// the new one is in <see cref="Rgb"/>
    /// </summary>
    public event Func<ValueChange<int>, Task> OnRgbChangeAsync = _ => Task.CompletedTask;
    private readonly string? _gatewaySid;
    private readonly ILoggerFactory _gatewayLoggerFactory;
    private readonly ILogger _logger;
    private bool _subscribed;
    private readonly SemaphoreSlim _discoveryLock = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private readonly CancellationToken _lifetimeToken;
    private readonly BoundedMessageQueue<(string Text, IPAddress? Source, DateTime ReceivedAt)> _messages = new()
    {
        MaxCount = 256,
        MaxBytes = 8 * 1024 * 1024
    };
    private Exception? _messageBufferFailure;
    internal int MaxPendingMessages { get => _messages.MaxCount; set => _messages.MaxCount = value; }
    internal int MaxPendingMessageBytes { get => _messages.MaxBytes; set => _messages.MaxBytes = value; }
    private readonly SemaphoreSlim _messagesAvailable = new(0);
    private readonly object _messagesLock = new();
    private Task _messageLoop = Task.CompletedTask;
    internal Func<DateTime> UtcNow { get => _host.UtcNow; set => _host.UtcNow = value; }
    internal TimeSpan AvailabilityCheckInterval
    {
        get => _host.AvailabilityCheckInterval;
        set => _host.AvailabilityCheckInterval = value;
    }
    internal Task MessageProcessingCompletion => _messageLoop;
    private int _disposed;
    // Requested on the first write command and cached, null until then: reading devices,
    // the light, sounds and arming do not need the developer mode of the gateway
    private string? _developerKey;
    private int _developerKeyRejected;
    private readonly SemaphoreSlim _developerKeyLock = new(1, 1);

    // Set while DiscoverDevicesAsync waits for the gateway to answer, null otherwise
    // its result is the task reading the devices, started once the gateway has answered
    private readonly object _ackLock = new();
    private bool _foreignAckPending;
    private PendingDiscovery? _asyncDiscovery;

    // Set while a repeated list request waits for its answer.
    private TaskCompletionSource<HashSet<string>>? _confirmationList;
    internal TimeSpan RemovalConfirmationDelay { get; set; } = TimeSpan.FromSeconds(2);

    private sealed class PendingDiscovery(CancellationToken token)
    {
        public CancellationToken Token { get; } = token;
        public TaskCompletionSource<Task> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private readonly object _notificationLock = new();
    private List<Task>? _discoveryNotifications;
    internal TimeSpan ForeignAckGracePeriod { get; set; } = TimeSpan.FromSeconds(1);
    internal Func<Task>? OnDiscoveryWaitExpiredAsync { get; set; }
    internal TimeSpan DiscoveryTimeout { get; set; } = TimeSpan.FromSeconds(10);
    internal TimeSpan DiscoveryRepeatInterval { get; set; } = TimeSpan.FromSeconds(2);
    private readonly IGateway2Transport _messageTransport;
    private readonly GatewayDeviceHost _host;
    private readonly GatewayDevices _devices;
    private readonly object _gatewayAvailabilityLock = new();
    private DateTime? _lastGatewayMessageUtc;
    private int _gatewayAvailabilityState = -1;
    private readonly FirstOccurrences _unsupportedModels = new();
    private readonly FirstOccurrences _unsupportedGatewayProperties = new();
    private readonly FirstOccurrences _unknownCommands = new();
    private IPAddress? _gatewaySource;
    private HashSet<string>? _gatewayDeviceSids;

    internal TimeSpan ReadDeviceInterval { get; set; } = TimeSpan.FromMilliseconds(25);
    internal TimeSpan ReadAnswerTimeout { get; set; } = TimeSpan.FromSeconds(1);
    internal Func<TimeSpan, CancellationToken, Task> ReadAnswerDelay { get; set; } = Task.Delay;
    internal int ReadAttempts { get; set; } = 3;
    // Sids whose read request has not been answered yet
    private readonly ConcurrentDictionary<string, byte> _awaitedReads = new();
    internal int AwaitedReadCount => _awaitedReads.Count;
    private TaskCompletionSource<bool>? _allReadsAnswered;
    /// <summary>Sounds that can be played through the gateway speaker.</summary>
    public enum Sound
    {
        /// <summary>Police car sound 1.</summary>
        PoliceCar1 = 0,
        /// <summary>Police car sound 2.</summary>
        PoliceCar2 = 1,
        /// <summary>Accident sound.</summary>
        Accident = 2,
        /// <summary>Countdown sound.</summary>
        Countdown = 3,
        /// <summary>Ghost sound.</summary>
        Ghost = 4,
        /// <summary>Sniper rifle sound.</summary>
        SniperRifle = 5,
        /// <summary>Battle sound.</summary>
        Battle = 6,
        /// <summary>Air raid sound.</summary>
        AirRaid = 7,
        /// <summary>Barking sound.</summary>
        Bark = 8,
        /// <summary>Doorbell sound.</summary>
        Doorbell = 10,
        /// <summary>Door knock sound.</summary>
        KnockAtDoor = 11,
        /// <summary>Amuse sound.</summary>
        Amuse = 12,
        /// <summary>Alarm clock sound.</summary>
        AlarmClock = 13,
        /// <summary>Mimix sound.</summary>
        Mimix = 20,
        /// <summary>Enthusiastic sound.</summary>
        Enthusiastic = 21,
        /// <summary>Classical guitar sound.</summary>
        GuitarClassic = 22,
        /// <summary>Ice World piano sound.</summary>
        IceWorldPiano = 23,
        /// <summary>Leisure Time sound.</summary>
        LeisureTime = 24,
        /// <summary>Childhood sound.</summary>
        ChildHood = 25,
        /// <summary>Morning Stream List sound.</summary>
        MorningStreamList = 26,
        /// <summary>Music box sound.</summary>
        MusicBox = 27,
        /// <summary>Orange sound.</summary>
        Orange = 28,
        /// <summary>Thinker sound.</summary>
        Thinker = 29,
        /// <summary>Custom sound slot 1.</summary>
        Custom1 = 10001,
        /// <summary>Custom sound slot 2.</summary>
        Custom2 = 10002,
        /// <summary>Custom sound slot 3.</summary>
        Custom3 = 10003,
    }
    /// <summary>Raised when a new sub-device is added to the gateway.</summary>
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
    /// <summary>
    /// Null until the first message from the gateway itself; then false when the gateway has sent nothing
    /// for <see cref="GatewayAvailabilityTimeout"/>. It remains null when multicast cannot reach this machine.
    /// </summary>
    public bool? IsAvailable => Volatile.Read(ref _gatewayAvailabilityState) switch
    {
        -1 => null,
        0 => false,
        1 => true,
        _ => null
    };

    /// <summary>How long the gateway may stay silent before it is reported unavailable. Defaults to one minute.</summary>
    public TimeSpan GatewayAvailabilityTimeout { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>Raised when gateway availability changes between true and false.</summary>
    public event Func<ValueChange<bool>, Task> OnAvailabilityChangedAsync = _ => Task.CompletedTask;
    /// <summary>Creates a gateway with default settings.</summary>
    public XiaomiGateway2(string ip, string token) : this(CreateTransports(ip, token, null), null, null) { }

    /// <summary>Creates a gateway with the supplied settings and prepares its UDP transport.</summary>
    public XiaomiGateway2(Gateway2Options options) : this(options, 54321, null) { }

    internal XiaomiGateway2(Gateway2Options options, int miioPort, Func<IGateway2Transport>? createUdp)
        : this(CreateTransports(ConnectionOptions.Validate(options).Ip, options.Token, options.LoggerFactory,
            options.MiioResponseTimeout, miioPort, createUdp, options.LocalAddress), options.GatewaySid, options.LoggerFactory)
    {
        DiscoveryTimeout = options.DiscoveryTimeout;
    }



    private static (IMiioTransport, IGateway2Transport) CreateTransports(string ip, string token, ILoggerFactory? loggerFactory,
        TimeSpan? timeout = null, int miioPort = 54321, Func<IGateway2Transport>? createUdp = null, string? localAddress = null) =>
        ResourceFactory.CreatePair<IMiioTransport, IGateway2Transport>(
            () => ConnectionOptions.CreateMiio(ip, token, timeout, miioPort),
            createUdp ?? (() => new UdpTransport(loggerFactory: MiHomeLogging.Resolve(loggerFactory),
                localAddress: ConnectionOptions.ParseLocalAddress(localAddress))));

    private XiaomiGateway2((IMiioTransport First, IGateway2Transport Second) transports, string? gatewaySid, ILoggerFactory? loggerFactory)
        : this(transports.First, transports.Second, gatewaySid, loggerFactory) { }

    internal XiaomiGateway2(IMiioTransport miioTransport, IGateway2Transport messageTransport, string? gatewaySid, ILoggerFactory? loggerFactory = null) : base(miioTransport)
    {
        _lifetimeToken = _lifetime.Token;
        _gatewayLoggerFactory = MiHomeLogging.Resolve(loggerFactory);
        _logger = _gatewayLoggerFactory.CreateLogger(GetType());
        _host = new GatewayDeviceHost(this, _logger);
        _devices = _host.Devices;
        _messageTransport = messageTransport;
        _gatewaySid = gatewaySid;

    }


    /// <summary>
    /// Sub-devices found so far
    /// </summary>
    public IReadOnlyList<GatewaySubDeviceBase> GetDevices() => _host.GetDevices();

    /// <summary>
    /// The sub-device with this id (sid) if it has been found and is of type <typeparamref name="T"/>, otherwise null
    /// </summary>
    public T? GetDeviceById<T>(string deviceId) where T : GatewaySubDeviceBase => _host.Get<T>(deviceId);

    async Task IGateway2Writer.WriteAsync(string sid, string model, CancellationToken cancellationToken, params (string Key, string Value)[] data)
    {
        ThrowIfDisposed();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeToken, cancellationToken);
        try
        {
            await _developerKeyLock.WaitAsync(linked.Token).ConfigureAwait(false);
            try
            {
                // Keep key changes out until the UDP command using this key has been sent.
                if (Interlocked.Exchange(ref _developerKeyRejected, 0) == 1) _developerKey = null;
                _developerKey ??= await GetDeveloperKeyAsync(linked.Token).ConfigureAwait(false);
                linked.Token.ThrowIfCancellationRequested();
                _messageTransport.SendWrite(sid, model, _developerKey, data);
            }
            finally { _developerKeyLock.Release(); }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && IsDisposed)
        {
            // The gateway was disposed during the command; the caller did not ask for cancellation.
            throw new ObjectDisposedException(GetType().Name);
        }
    }

    private bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    private void ThrowIfDisposed()
    {
        if (IsDisposed) throw new ObjectDisposedException(GetType().Name);
    }

    /// <inheritdoc/>
    public override void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _host.EventTasks.Stop();
        ResourceCleanup.DisposeAll(
            StopMessageProcessing,
            _lifetime.Dispose,
            _messageTransport.Dispose,
            _devices.DisposeAll,
            () => base.Dispose());
    }

    /// <summary>
    /// Disposes the gateway and completes when its background work has stopped and running event handlers have returned;
    /// no event handler is invoked after this method completes. Called from inside an event handler of this gateway or
    /// one of its devices, it does not wait for handlers.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        Dispose();
        var devices = _host.GetDevices();
        var backgroundTasks = new List<Task> { _messageLoop, _host.AvailabilityLoop };
        if (_messageTransport is UdpTransport udpTransport)
            backgroundTasks.Add(udpTransport.Completion);
        await GatewayDeviceHost.WaitForTasksAsync(backgroundTasks, _logger).ConfigureAwait(false);
        await _host.WaitForEventsAsync(devices, _logger).ConfigureAwait(false);
    }

    EventTaskTracker IEventTaskTracker.EventTasks => _host.EventTasks;

    private void StopMessageProcessing()
    {
        lock (_messagesLock)
        {
            ResourceCleanup.DisposeAll(
                _lifetime.Cancel,
                () => _messageTransport.OnMessageReceived -= OnMessageReceived,
                () =>
                {
                    _ = _messageLoop.ContinueWith(completed =>
                    {
                        lock (_messagesLock)
                        {
                            _messages.Clear();
                        }
                        _messagesAvailable.Dispose();
                    }, TaskScheduler.Default);
                });
        }
    }

    /// <inheritdoc/>
    public override string ToString() =>
        $"Model: {MARKET_MODEL} {MODEL}, Sid: {Sid}, Illumination: {Illumination}, Rgb: {Rgb}, ProtoVersion: {ProtoVersion}";
}
