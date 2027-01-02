using MiHomeLib.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace MiHomeLib.Devices;

/// <summary>
/// Common base class for all gateway sub-devices (both XiaomiGateway2 and MqttGateway hierarchies).
/// Contains shared properties and behavior: logging, last message timestamp, device identification.
/// </summary>
public abstract class GatewaySubDeviceBase : IDisposable, IEventTaskTracker
{
    private int _disposed;
    private readonly EventTaskTracker _eventTasks = new();
    private readonly object _availabilityLock = new();
    private TimeSpan? _availabilityTimeout;
    private bool _availabilityTimeoutSet;
    private DateTime? _addedUtc;
    private int _isAvailable = 1;
    private protected bool IsDisposed => Volatile.Read(ref _disposed) != 0;
    private protected bool BeginDispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return false;
        _eventTasks.Stop();
        return true;
    }
    /// <summary>Stops event delivery and releases the device's resources.</summary>
    public virtual void Dispose() => BeginDispose();

    // Category is the concrete device type, so logging can be tuned per device
    private protected readonly ILogger _logger;

    private protected GatewaySubDeviceBase(ILoggerFactory loggerFactory) => _logger = loggerFactory.CreateLogger(GetType());

    /// <summary>
    /// Primary device identifier (Did for MqttGateway devices, Sid for XiaomiGateway2 devices)
    /// </summary>
    public abstract string DeviceId { get; }

    /// <summary>
    /// UTC time when the library received the last message from this device, null until the first message.
    /// </summary>
    public DateTime? LastTimeMessageReceived
    {
        get => _lastTimeMessageReceived;
        internal set
        {
            _lastTimeMessageReceived = value;
            // Availability is checked against the monotonic scale, so a change of the system clock does not report devices unavailable.
            _lastMessageMonotonicUtc = value is { } wall ? ToMonotonicTime(wall) : null;
        }
    }

    private DateTime? _lastTimeMessageReceived;
    private DateTime? _lastMessageMonotonicUtc;

    /// <summary>Converts a system-clock time to the scale of <see cref="MonotonicTime.UtcNow"/>; replaced in tests.</summary>
    internal Func<DateTime, DateTime> ToMonotonicTime { get; set; } = MonotonicTime.FromWallClock;

    /// <summary>UTC time supplied by the source of the last message, null when the message has no source timestamp.</summary>
    public DateTime? LastMessageSourceTimeUtc { get; internal set; }

    internal Func<DeviceEvent, Task>? EventSink { get; set; }
    internal object? EventOwner { get; set; }

    internal Task WhenEventsCompleted() => _eventTasks.WhenCompleted();

    /// <summary>
    /// False after no message has come from the device for <see cref="AvailabilityTimeout"/>;
    /// true again with its next message. True for a device that has not been checked yet.
    /// </summary>
    public bool IsAvailable => Volatile.Read(ref _isAvailable) != 0;

    /// <summary>
    /// How long the device may stay silent before it is reported unavailable; null turns the check off.
    /// Defaults to three hours for Zigbee devices and null for BLE and Mesh devices.
    /// </summary>
    public TimeSpan? AvailabilityTimeout
    {
        get { lock (_availabilityLock) return _availabilityTimeout; }
        set
        {
            if (value is { } timeout && timeout <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(value), "Availability timeout must be greater than zero.");
            lock (_availabilityLock)
            {
                _availabilityTimeout = value;
                _availabilityTimeoutSet = true;
            }
        }
    }

    /// <summary>Raised when <see cref="IsAvailable"/> changes.</summary>
    public event Func<ValueChange<bool>, Task> OnAvailabilityChangedAsync = _ => Task.CompletedTask;

    /// <summary>
    /// Parse incoming data payload from the gateway
    /// </summary>
    internal abstract void ParseData(string command);

    // Borrowed elements are consumed synchronously while the gateway's JsonDocument is alive.
    // The string fallback preserves the contract of other GatewaySubDeviceBase implementations.
    internal virtual void ParseData(JsonElement data) => ParseData(data.GetRawText());

    internal virtual void ParseData(IEnumerable<JsonElement> data) => ParseData(JsonSerializer.Serialize(System.Linq.Enumerable.ToArray(data), MiHomeJsonContext.Default.JsonElementArray));

    /// <summary>
    /// True while an answer to a read request is applied. It repeats the current state,
    /// so it raises events only for the values that changed.
    /// </summary>
    private protected bool AppliesReadAnswer { get; private set; }

    internal void ParseReadAnswer(string data)
    {
        AppliesReadAnswer = true;
        try { ParseData(data); }
        finally { AppliesReadAnswer = false; }
    }

    /// <summary>
    /// Whether the state can be read from Gateway 2 after an outage. False for buttons, motion and other devices
    /// that report events: an answer could repeat an event that happened before.
    /// </summary>
    internal virtual bool HasReadableGateway2State => false;

    internal void InitializeAvailabilityTimeout(TimeSpan? defaultTimeout)
    {
        lock (_availabilityLock)
        {
            if (_availabilityTimeoutSet) return;
            _availabilityTimeout = defaultTimeout;
            _availabilityTimeoutSet = true;
        }
    }

    internal void MarkMessageReceived(DateTime receivedUtc) => MarkMessageReceived(receivedUtc, null, updateSourceTime: false);

    internal void MarkMessageReceived(DateTime receivedUtc, DateTime? sourceUtc) =>
        MarkMessageReceived(receivedUtc, sourceUtc, updateSourceTime: true);

    private void MarkMessageReceived(DateTime receivedUtc, DateTime? sourceUtc, bool updateSourceTime)
    {
        var becameAvailable = false;
        lock (_availabilityLock)
        {
            LastTimeMessageReceived = receivedUtc;
            if (updateSourceTime) LastMessageSourceTimeUtc = sourceUtc;
            becameAvailable = Interlocked.CompareExchange(ref _isAvailable, 1, 0) == 0;
        }

        if (!becameAvailable) return;
        MiHomeMetrics.RecordDeviceAvailabilityChanged(true);
        RaiseEvent(nameof(OnAvailabilityChangedAsync), OnAvailabilityChangedAsync,
            new ValueChange<bool>(false, true, MessageReception.UtcNow));
    }

    internal void MarkAdded(DateTime utc)
    {
        lock (_availabilityLock) _addedUtc = ToMonotonicTime(utc);
    }

    internal void CheckAvailability(DateTime nowUtc)
    {
        var becameUnavailable = false;
        lock (_availabilityLock)
        {
            if (_availabilityTimeout is not { } timeout || Volatile.Read(ref _isAvailable) == 0)
                return;

            var lastMessageUtc = _lastMessageMonotonicUtc ?? _addedUtc;
            if (lastMessageUtc is null || nowUtc - lastMessageUtc.Value <= timeout)
                return;

            becameUnavailable = Interlocked.CompareExchange(ref _isAvailable, 0, 1) == 1;
        }

        if (!becameUnavailable) return;
        MiHomeMetrics.RecordDeviceAvailabilityChanged(false);
        RaiseEvent(nameof(OnAvailabilityChangedAsync), OnAvailabilityChangedAsync,
            new ValueChange<bool>(true, false, MessageReception.UtcNow));
    }

    /// <summary>
    /// Format base device info string with market model, model and device identifier
    /// </summary>
    private protected virtual string GetBaseInfo(string marketModel, string model) => $"Device: {marketModel} {model} {DeviceId}, ";

    /// <summary>
    /// Assigns the value through <paramref name="assign"/> and raises the change event with the previous and the new value
    /// </summary>
    private protected void SetAndRaise<T>(string eventName, T previous, Func<T> assign, Func<ValueChange<T>, Task> handlers)
    {
        var current = assign();
        if (AppliesReadAnswer && EqualityComparer<T>.Default.Equals(previous, current)) return;
        RaiseEvent(eventName, handlers, new ValueChange<T>(previous, current, MessageReception.UtcNow));
    }

    private protected void RaiseEvent(string eventName, Func<Task> handlers) => _ = RaiseEventAsync(eventName, handlers);
    private protected void RaiseEvent<T>(string eventName, Func<T, Task> handlers, T value) => _ = RaiseEventAsync(eventName, handlers, value);
    private protected void RaiseEvent<T1, T2>(string eventName, Func<T1, T2, Task> handlers, T1 first, T2 second) =>
        _ = RaiseEventAsync(eventName, handlers, first, second);

    private protected Task RaiseEventAsync(string eventName, Func<Task> handlers) =>
        RaiseEventAsync(eventName, Array.Empty<object>(), () => AsyncEvents.InvokeAsync(handlers, handler => handler(), LogEventError, EventOwner ?? this));
    private protected Task RaiseEventAsync<T>(string eventName, Func<T, Task> handlers, T value) =>
        RaiseEventAsync(eventName, new object[] { value! }, () => AsyncEvents.InvokeAsync(handlers, handler => handler(value), LogEventError, EventOwner ?? this));
    private protected Task RaiseEventAsync<T1, T2>(string eventName, Func<T1, T2, Task> handlers, T1 first, T2 second) =>
        RaiseEventAsync(eventName, new object[] { first!, second! }, () =>
            AsyncEvents.InvokeAsync(handlers, handler => handler(first, second), LogEventError, EventOwner ?? this));

    private protected void RaiseEvent(Func<Task> handlers) => _ = RaiseEventAsync(handlers);
    private protected void RaiseEvent<T>(Func<T, Task> handlers, T value) => _ = RaiseEventAsync(handlers, value);
    private protected void RaiseEvent<T1, T2>(Func<T1, T2, Task> handlers, T1 first, T2 second) =>
        _ = RaiseEventAsync(handlers, first, second);

    private protected Task RaiseEventAsync(Func<Task> handlers) =>
        _eventTasks.Run(() => AsyncEvents.InvokeAsync(handlers, handler => handler(), LogEventError, EventOwner ?? this));
    private protected Task RaiseEventAsync<T>(Func<T, Task> handlers, T value) =>
        _eventTasks.Run(() => AsyncEvents.InvokeAsync(handlers, handler => handler(value), LogEventError, EventOwner ?? this));
    private protected Task RaiseEventAsync<T1, T2>(Func<T1, T2, Task> handlers, T1 first, T2 second) =>
        _eventTasks.Run(() => AsyncEvents.InvokeAsync(handlers, handler => handler(first, second), LogEventError, EventOwner ?? this));

    private Task RaiseEventAsync(string eventName, IReadOnlyList<object> arguments, Func<Task> invokeDeviceHandlers) =>
        _eventTasks.Run(() =>
    {
        var deviceNotification = invokeDeviceHandlers();
        if (EventSink is not { } eventSink) return deviceNotification;

        var deviceEvent = new DeviceEvent(this, eventName, arguments, MessageReception.UtcNow);
        var gatewayNotification = AsyncEvents.InvokeAsync(eventSink, handler => handler(deviceEvent), LogEventError, EventOwner ?? this);
        return Task.WhenAll(deviceNotification, gatewayNotification);
    });

    EventTaskTracker IEventTaskTracker.EventTasks => _eventTasks;

    private void LogEventError(Exception e) => _logger.LogError(e, "Processing an event of device '{DeviceId}' failed", DeviceId);
}
