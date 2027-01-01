using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiHomeLib.Helpers;

namespace MiHomeLib.MqttGateway;

internal sealed partial class MqttTransport : IMqttTransport, IMqttConnectionEvents, IMqttCommandTransport
{
    private const int TIMEOUT_MS = 5_000;
    private const ushort KEEP_ALIVE_SECONDS = 15;
    private static readonly Encoding Utf8 = Encoding.UTF8;
    private readonly string _ip;
    private readonly int _port;
    private readonly string[] _listenTopics;
    private readonly string _commandsTopic;
    private readonly int _maxPacketBytes;
    private readonly TimeSpan _operationTimeout;
    private readonly TimeSpan _pingInterval;
    private readonly TimeSpan _pingResponseTimeout;
    private readonly ILogger _logger;
    private readonly object _writeLock = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly CancellationToken _lifetimeToken;
    private Connection? _connection;
    private Task _connectionCompletion = Task.CompletedTask;
    private Task _reconnectTask = Task.CompletedTask;
    private int _disposed;
    private ushort _packetId;
    private readonly MqttCommandTracker _commands = new();
    private readonly object _deliveryLock = new();
    private readonly BoundedMessageQueue<PublishedMessage> _deliveries = new()
    {
        MaxCount = MAX_PENDING_MESSAGES,
        MaxBytes = MAX_PENDING_BYTES
    };
    private readonly SemaphoreSlim _deliveryAvailable = new(0);
    private Task _deliveryTask = Task.CompletedTask;
    private const int MAX_PENDING_MESSAGES = 256;
    private const int MAX_PENDING_BYTES = 8 * 1024 * 1024;

    internal IReadOnlyList<TimeSpan> ReconnectDelays { get; set; } =
        [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5),
         TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)];

    internal Func<byte, CancellationToken, Task>? BeforePacketWriteAsync { get; set; }
    internal CancellationToken LifetimeToken => _lifetimeToken;

    internal Task Completion
    {
        get
        {
            lock (_writeLock) return GetCompletion();
        }
    }

    // The caller of ConnectAsync receives its error. Shutdown only waits for the attempt to finish.
    private Task GetCompletion() => Task.WhenAll(_connectionCompletion, _reconnectTask, _deliveryTask,
        _connectTask?.ContinueWith(attempt => { _ = attempt.Exception; }, CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default) ?? Task.CompletedTask);

    public MqttTransport(string ip, int port, string[] listenTopics, string commandsTopic, ILoggerFactory loggerFactory,
        TimeSpan? operationTimeout = null, TimeSpan? pingInterval = null, TimeSpan? pingResponseTimeout = null,
        int maxPacketBytes = 1024 * 1024, IReadOnlyList<TimeSpan>? reconnectDelays = null)
    {
        _ip = ip;
        _port = port;
        _listenTopics = (string[])listenTopics.Clone();
        _commandsTopic = commandsTopic;
        _maxPacketBytes = maxPacketBytes;
        _operationTimeout = operationTimeout ?? TimeSpan.FromMilliseconds(TIMEOUT_MS);
        _pingInterval = pingInterval ?? TimeSpan.FromSeconds(KEEP_ALIVE_SECONDS / 2);
        _pingResponseTimeout = pingResponseTimeout ?? TimeSpan.FromSeconds(KEEP_ALIVE_SECONDS);
        if (reconnectDelays is not null) ReconnectDelays = reconnectDelays.ToArray();
        _logger = loggerFactory.CreateLogger(GetType());
        _lifetimeToken = _lifetime.Token;

        try
        {
            if (_maxPacketBytes < 1) throw new ArgumentOutOfRangeException(nameof(maxPacketBytes));
            if (_operationTimeout <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(operationTimeout), operationTimeout, "MQTT operation timeout must be positive.");
            if (_pingInterval <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(pingInterval), pingInterval, "MQTT ping interval must be positive.");
            if (_pingResponseTimeout <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(pingResponseTimeout), pingResponseTimeout, "MQTT ping response timeout must be positive.");
            _deliveryTask = Task.Run(DeliverMessagesAsync);
        }
        catch
        {
            _lifetime.Cancel();
            _lifetime.Dispose();
            throw;
        }
    }

    private Task? _connectTask;
    private TaskCompletionSource<bool>? _connectionRestored;
    private int _connected;

    /// <summary>
    /// Opens the initial connection or waits for the automatic reconnect loop after a connection loss.
    /// </summary>
    internal Task EnsureConnectedAsync(CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        cancellationToken.ThrowIfCancellationRequested();
        Task connect;
        lock (_writeLock)
        {
            ThrowIfDisposed();
            if (_connection is not null) return Task.CompletedTask;
            if (_connectionRestored is { } restoring) connect = WaitForRestoreAsync(restoring.Task);
            else
            {
                if (_connectTask is not { IsCompleted: false }) _connectTask = ConnectAsync();
                connect = _connectTask;
            }
        }
        return cancellationToken.CanBeCanceled ? WaitForConnectionAsync(connect, cancellationToken) : connect;
    }

    private async Task WaitForRestoreAsync(Task restored)
    {
        if (!await restored.CompletesWithinAsync(_operationTimeout, CancellationToken.None).ConfigureAwait(false))
            throw new TimeoutException($"MQTT connection to the gateway {_ip}:{_port} is lost and was not restored within {_operationTimeout.TotalSeconds} seconds; reconnecting continues in the background.");
        await restored.ConfigureAwait(false);
    }

    // The attempt is shared by every caller, so a canceled caller stops waiting without stopping the attempt.
    private static async Task WaitForConnectionAsync(Task connect, CancellationToken cancellationToken)
    {
        await connect.CompletesWithinAsync(null, cancellationToken).ConfigureAwait(false);
        await connect.ConfigureAwait(false);
    }

    private async Task ConnectAsync()
    {
        var connection = await Connection.OpenAsync(this, _lifetimeToken).ConfigureAwait(false);
        try
        {
            lock (_writeLock)
            {
                ThrowIfDisposed();
                _connection = connection;
                connection.Start();
                _connectionCompletion = connection.Completion;
                Volatile.Write(ref _connected, 1);
            }
        }
        catch
        {
            connection.Close();
            throw;
        }
    }

    public event Action<string, string> OnMessageReceived = (_, _) => { };
    public event Action ConnectionLost = () => { };
    public event Action ConnectionRestored = () => { };

    public Task SendMessageAsync(string message, CancellationToken cancellationToken) =>
        PublishAsync(_commandsTopic, message, cancellationToken);

    public async Task SendCommandAsync(string message, CancellationToken cancellationToken = default)
    {
        using var commandCancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeToken, cancellationToken);
        await _commands.SendAsync(message, (request, token) => PublishAsync(_commandsTopic, request, token),
            _operationTimeout, commandCancellation.Token).ConfigureAwait(false);
    }

    public async Task PublishAsync(string topic, string message, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        cancellationToken.ThrowIfCancellationRequested();
        // Only the very first use opens the connection; after a loss the reconnect loop owns it and a publish
        // keeps reporting the established "lost, reconnecting" failure instead of opening a second connection.
        if (Volatile.Read(ref _connected) == 0)
            await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);
        var body = new MemoryStream();
        WriteMqttString(body, topic);
        var payload = Utf8.GetBytes(message);
        body.Write(payload, 0, payload.Length);
        await SendPacketAsync(0x30, body.ToArray(), cancellationToken).ConfigureAwait(false);
    }

    private async Task SendPacketAsync(byte header, byte[] body, CancellationToken cancellationToken)
    {
        Connection connection;
        lock (_writeLock)
        {
            ThrowIfDisposed();
            connection = _connection ?? throw new InvalidOperationException(
                $"MQTT connection to the gateway {_ip}:{_port} is lost, reconnecting.");
        }
        await connection.SendPacketAsync(header, body, cancellationToken).ConfigureAwait(false);
    }

    public void Dispose()
    {
        if (!BeginDispose(out var connection)) return;
        try { connection?.Close(sendDisconnect: true); }
        finally { FinishDispose(); }
    }

    internal async ValueTask DisposeAsync()
    {
        if (!BeginDispose(out var connection)) return;
        try
        {
            if (connection is not null) await connection.CloseAsync(sendDisconnect: true).ConfigureAwait(false);
        }
        finally { FinishDispose(); }
    }

    private bool BeginDispose(out Connection? connection)
    {
        lock (_writeLock)
        {
            connection = null;
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return false;
            _lifetime.Cancel();
            _connectionRestored?.TrySetCanceled();
            connection = _connection;
            _connection = null;
            return true;
        }
    }

    private void FinishDispose()
    {
        var completion = Completion;
        lock (_deliveryLock) _deliveries.Clear();
        _ = completion.ContinueWith(_ =>
        {
            _deliveryAvailable.Dispose();
            _lifetime.Dispose();
        }, TaskScheduler.Default);
    }

    private void OnConnectionFailed(Connection connection, Exception exception)
    {
        lock (_writeLock)
        {
            if (Volatile.Read(ref _disposed) != 0 || !ReferenceEquals(connection, _connection)) return;
            _connection = null;
            _connectionRestored = new(TaskCreationOptions.RunContinuationsAsynchronously);
            connection.Close();
        }
        _logger.LogWarning(exception, "MQTT connection to the gateway is lost, reconnecting");
        _commands.Disconnect();
        MiHomeMetrics.RecordMqttConnectionLost();
        RaiseConnectionEvent(ConnectionLost);
        lock (_writeLock)
        {
            if (Volatile.Read(ref _disposed) == 0)
                _reconnectTask = ReconnectAfterAsync(_reconnectTask);
        }
    }

    private async Task ReconnectAfterAsync(Task previous)
    {
        // A newly restored connection may fail before the preceding reconnect task returns.
        await previous.ConfigureAwait(false);
        await ReconnectLoopAsync().ConfigureAwait(false);
    }

    private async Task ReconnectLoopAsync()
    {
        var attempt = 0;
        while (!_lifetimeToken.IsCancellationRequested)
        {
            try
            {
                var delays = ReconnectDelays;
                await Task.Delay(delays[Math.Min(attempt, delays.Count - 1)], _lifetimeToken).ConfigureAwait(false);
                if (attempt < delays.Count - 1) attempt++;
                var connection = await Connection.OpenAsync(this, _lifetimeToken).ConfigureAwait(false);
                lock (_writeLock)
                {
                    if (Volatile.Read(ref _disposed) != 0)
                    {
                        connection.Close();
                        return;
                    }
                    _connection = connection;
                    _connectionRestored?.TrySetResult(true);
                    _connectionRestored = null;
                }
                _logger.LogInformation("MQTT connection to the gateway is restored");
                MiHomeMetrics.RecordMqttConnectionRestored();
                RaiseConnectionEvent(ConnectionRestored);
                lock (_writeLock)
                {
                    // Announce restoration before a new receive loop can report another loss.
                    if (ReferenceEquals(_connection, connection) && Volatile.Read(ref _disposed) == 0)
                    {
                        connection.Start();
                        _connectionCompletion = connection.Completion;
                    }
                }
                return;
            }
            catch (Exception) when (_lifetimeToken.IsCancellationRequested) { return; }
            catch (Exception exception)
            {
                _logger.LogDebug(exception, "MQTT reconnect attempt failed.");
            }
        }
    }

    private void RaiseConnectionEvent(Action handlers)
    {
        if (handlers is null) return;
        foreach (Action handler in handlers.GetInvocationList())
        {
            try { handler(); }
            catch (Exception exception) { _logger.LogError(exception, "Connection event subscriber failed."); }
        }
    }

    private ushort NextPacketId()
    {
        lock (_writeLock)
        {
            if (++_packetId == 0) ++_packetId;
            return _packetId;
        }
    }

    private void ThrowIfDisposed()
    {
        if (Volatile.Read(ref _disposed) != 0)
            throw new ObjectDisposedException(nameof(MqttTransport));
    }

    private static byte[] BuildConnectPayload()
    {
        var body = new MemoryStream();
        WriteMqttString(body, "MQTT");
        body.WriteByte(4);
        body.WriteByte(0x02);
        WriteUInt16(body, KEEP_ALIVE_SECONDS);
        WriteMqttString(body, "MiHomeLib-" + Guid.NewGuid().ToString("N"));
        return body.ToArray();
    }

    private static byte[] BuildSubscribePayload(ushort packetId, string[] topics)
    {
        var body = new MemoryStream();
        WriteUInt16(body, packetId);
        foreach (var topic in topics)
        {
            WriteMqttString(body, topic);
            body.WriteByte(0);
        }
        return body.ToArray();
    }

    private async Task HandlePublishAsync(Connection connection, MqttPacket packet)
    {
        var message = ParsePublish(packet);
        _commands.Receive(message.Payload);
        EnqueuePublish(message);
        await connection.AcknowledgeAsync(message.PacketId, _lifetimeToken).ConfigureAwait(false);
    }

    private void EnqueuePublish(PublishedMessage message)
    {
        lock (_deliveryLock)
        {
            if (_lifetimeToken.IsCancellationRequested) return;
            var size = Utf8.GetByteCount(message.Topic) + Utf8.GetByteCount(message.Payload);
            // Disconnect on overload so the loss is visible to the client.
            if (!_deliveries.TryEnqueue(message, size))
                throw new IOException("MQTT application delivery queue is full. A subscriber is processing messages too slowly.");
            _deliveryAvailable.Release();
        }
    }

    private async Task DeliverMessagesAsync()
    {
        try
        {
            while (true)
            {
                await _deliveryAvailable.WaitAsync(_lifetimeToken).ConfigureAwait(false);
                PublishedMessage message;
                lock (_deliveryLock)
                {
                    if (_lifetimeToken.IsCancellationRequested) return;
                    if (!_deliveries.TryDequeue(out message)) continue;
                }
                MessageReception.Run(message.ReceivedAt, () => DeliverPublish(message));
            }
        }
        catch (OperationCanceledException) when (_lifetimeToken.IsCancellationRequested) { }
    }

    private static PublishedMessage ParsePublish(MqttPacket packet)
    {
        if (packet.Body.Length < 2)
            throw new InvalidDataException("The MQTT broker sent an invalid publish packet.");

        var topicLength = ReadUInt16(packet.Body, 0);
        if (packet.Body.Length < topicLength + 2)
            throw new InvalidDataException("The MQTT broker sent an invalid publish topic.");

        var topic = Utf8.GetString(packet.Body, 2, topicLength);
        var payloadOffset = topicLength + 2;
        var qualityOfService = (packet.Header >> 1) & 0x03;
        ushort packetId = 0;
        if (qualityOfService > 1)
            throw new InvalidDataException("The MQTT broker sent an unsupported publish quality of service.");
        if (qualityOfService == 1)
        {
            if (packet.Body.Length < payloadOffset + 2)
                throw new InvalidDataException("The MQTT broker sent an invalid publish packet identifier.");
            packetId = ReadUInt16(packet.Body, payloadOffset);
            payloadOffset += 2;
        }

        var payload = Utf8.GetString(packet.Body, payloadOffset, packet.Body.Length - payloadOffset);
        return new PublishedMessage(topic, payload, qualityOfService == 1 ? packetId : null);
    }

    private void DeliverPublish(PublishedMessage message)
    {
        var handlers = OnMessageReceived;
        if (handlers is not null)
        {
            foreach (Action<string, string> handler in handlers.GetInvocationList())
            {
                if (_lifetimeToken.IsCancellationRequested) return;
                try { handler(message.Topic, message.Payload); }
                catch (Exception exception) { _logger.LogError(exception, "MQTT subscriber failed."); }
            }
        }
    }

    private readonly struct PublishedMessage(string topic, string payload, ushort? packetId)
    {
        public DateTime ReceivedAt { get; } = DateTime.UtcNow;
        public string Topic { get; } = topic;
        public string Payload { get; } = payload;
        public ushort? PacketId { get; } = packetId;
    }

    private static void WriteMqttString(Stream stream, string value)
    {
        var bytes = Utf8.GetBytes(value);
        if (bytes.Length > ushort.MaxValue)
            throw new ArgumentException("An MQTT string cannot exceed 65,535 UTF-8 bytes.", nameof(value));
        WriteUInt16(stream, (ushort)bytes.Length);
        stream.Write(bytes, 0, bytes.Length);
    }

    private static void WriteUInt16(Stream stream, ushort value)
    {
        stream.WriteByte((byte)(value >> 8));
        stream.WriteByte((byte)value);
    }

    private static ushort ReadUInt16(byte[] bytes, int offset) =>
        (ushort)((bytes[offset] << 8) | bytes[offset + 1]);

    private static void WriteRemainingLength(Stream stream, int length)
    {
        do
        {
            var encodedByte = (byte)(length % 128);
            length /= 128;
            if (length > 0)
                encodedByte |= 0x80;
            stream.WriteByte(encodedByte);
        } while (length > 0);
    }

}
