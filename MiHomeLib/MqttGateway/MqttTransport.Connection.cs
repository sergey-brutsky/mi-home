using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiHomeLib.Helpers;

namespace MiHomeLib.MqttGateway;

internal sealed partial class MqttTransport
{
    private sealed class MqttPacket(byte header, byte[] body)
    {
        public byte Header { get; } = header;
        public byte[] Body { get; } = body;
    }

    private sealed class Connection
    {
        private readonly MqttTransport _owner;
        private readonly TcpClient _client = new();
        private NetworkStream _stream = null!;
        private readonly byte[] _readByteBuffer = new byte[1];
        private readonly Queue<PublishedMessage> _pendingPublishes = new();
        private int _pendingPublishBytes;
        private readonly CancellationTokenSource _cancellation = new();
        private readonly CancellationToken _cancellationToken;
        private readonly SemaphoreSlim _sendGate = new(1, 1);
        private Task _receiveTask = Task.CompletedTask;
        private Task _keepAliveTask = Task.CompletedTask;
        private long _pingSent;
        private int _stopped;
        public Task Completion => Task.WhenAll(_receiveTask, _keepAliveTask);

        private Connection(MqttTransport owner)
        {
            _owner = owner;
            _cancellationToken = _cancellation.Token;
        }

        public static async Task<Connection> OpenAsync(MqttTransport owner, CancellationToken cancellationToken)
        {
            var connection = new Connection(owner);
            try
            {
                using (owner._lifetimeToken.Register(() => connection.Close()))
                {
                    await GatewayConnection.ConnectAsync(connection._client, owner._ip, owner._port, "MQTT",
                        " (see the gateway page in the project wiki)", owner._lifetimeToken).ConfigureAwait(false);
                    connection._stream = connection._client.GetStream();
                    // Bounds only the synchronous DISCONNECT write in Close; asynchronous writes have their own timeout.
                    connection._stream.WriteTimeout = (int)Math.Min(int.MaxValue, owner._operationTimeout.TotalMilliseconds);
                    await connection.SendPacketAsync(0x10, BuildConnectPayload(), cancellationToken).ConfigureAwait(false);
                    var connAck = await connection.WaitForAsync(connection.ReadPacketAsync(connection._cancellationToken),
                        "receive the MQTT connection acknowledgement", null, cancellationToken).ConfigureAwait(false);
                    if (connAck.Header != 0x20 || connAck.Body.Length != 2 ||
                        connAck.Body[0] != 0 || connAck.Body[1] != 0)
                    {
                        var returnCode = connAck.Header == 0x20 && connAck.Body.Length == 2 ? connAck.Body[1] : -1;
                        throw new IOException($"The MQTT broker rejected the connection (return code {returnCode}).");
                    }

                    var subscribePacketId = owner.NextPacketId();
                    await connection.SendPacketAsync(0x82, BuildSubscribePayload(subscribePacketId, owner._listenTopics),
                        cancellationToken).ConfigureAwait(false);
                    await connection.WaitForSubscriptionAckAsync(subscribePacketId, owner._listenTopics.Length,
                        cancellationToken).ConfigureAwait(false);
                    owner._lifetimeToken.ThrowIfCancellationRequested();
                }
                owner._logger.LogInformation("MQTT client connected to the broker --> {Ip}:{Port}", owner._ip, owner._port);
                owner._logger.LogInformation("MQTT client subscribed to the topics --> {Topics}", string.Join(",", owner._listenTopics));
                return connection;
            }
            catch
            {
                connection.Close();
                throw;
            }
        }

        public void Start()
        {
            // Assignment is protected by the owner's write lock before failure callbacks can run.
            _receiveTask = Task.Run(ReceiveLoopAsync);
            _keepAliveTask = Task.Run(KeepAliveLoopAsync);
        }

        public void Close(bool sendDisconnect = false)
        {
            if (Interlocked.Exchange(ref _stopped, 1) != 0) return;
            try
            {
                // A write in flight finishes first (it is bounded by the operation timeout), so DISCONNECT never lands
                // inside another packet. Writes that take the gate after this point see the connection stopped.
                if (sendDisconnect && _sendGate.Wait(_owner._operationTimeout))
                {
                    try { _stream?.Write(new byte[] { 0xE0, 0 }, 0, 2); }
                    finally { _sendGate.Release(); }
                }
            }
            catch (IOException exception)
            {
                _owner._logger.LogDebug(exception, "Could not send the MQTT disconnect packet.");
            }
            catch (ObjectDisposedException exception)
            {
                _owner._logger.LogDebug(exception, "MQTT connection was already closed.");
            }
            finally { FinishClose(); }
        }

        public async ValueTask CloseAsync(bool sendDisconnect)
        {
            if (Interlocked.Exchange(ref _stopped, 1) != 0) return;
            try
            {
                if (sendDisconnect && await _sendGate.WaitAsync(_owner._operationTimeout).ConfigureAwait(false))
                {
                    try
                    {
                        using var timeout = new CancellationTokenSource(_owner._operationTimeout);
                        // Older NetworkStream implementations ignore cancellation after the write starts.
                        using (timeout.Token.Register(() => _client.Close()))
                            await _stream.WriteAsync(new byte[] { 0xE0, 0 }, 0, 2, timeout.Token).ConfigureAwait(false);
                    }
                    finally { _sendGate.Release(); }
                }
            }
            catch (Exception exception) when (exception is IOException or OperationCanceledException)
            {
                _owner._logger.LogDebug(exception, "Could not send the MQTT disconnect packet.");
            }
            catch (ObjectDisposedException exception)
            {
                _owner._logger.LogDebug(exception, "MQTT connection was already closed.");
            }
            finally { FinishClose(); }
        }

        private void FinishClose()
        {
            // Wake pending sends. A waiter or a finishing write may still release the gate.
            _cancellation.Cancel();
            _client.Close();
            _ = Completion.ContinueWith(_ => _cancellation.Dispose(), TaskScheduler.Default);
        }

        private async Task ReceiveLoopAsync()
        {
            try
            {
                // Handshake publications are delivered only after this connection becomes current.
                while (_pendingPublishes.Count > 0 && !_cancellationToken.IsCancellationRequested)
                    _owner.EnqueuePublish(_pendingPublishes.Dequeue());
                while (!_cancellationToken.IsCancellationRequested)
                {
                    var packet = await ReadPacketAsync(_cancellationToken).ConfigureAwait(false);
                    switch (packet.Header >> 4)
                    {
                        case 3:
                            await _owner.HandlePublishAsync(this, packet).ConfigureAwait(false);
                            break;
                        case 12:
                            await SendPacketAsync(0xD0, Array.Empty<byte>(), _cancellationToken).ConfigureAwait(false);
                            break;
                        case 13:
                            Interlocked.Exchange(ref _pingSent, 0);
                            break;
                        case 14:
                            throw new IOException("The MQTT broker disconnected the client.");
                    }
                }
            }
            catch (Exception) when (_cancellationToken.IsCancellationRequested) { }
            catch (Exception exception) { _owner.OnConnectionFailed(this, exception); }
        }

        private async Task KeepAliveLoopAsync()
        {
            try
            {
                while (!_cancellationToken.IsCancellationRequested)
                {
                    await Task.Delay(_owner._pingInterval, _cancellationToken).ConfigureAwait(false);
                    var sent = Interlocked.Read(ref _pingSent);
                    if (sent != 0)
                    {
                        if (MonotonicTime.UtcNow.Ticks - sent > _owner._pingResponseTimeout.Ticks)
                            throw new TimeoutException("MQTT broker did not answer the keep-alive ping.");
                        continue;
                    }
                    Interlocked.Exchange(ref _pingSent, MonotonicTime.UtcNow.Ticks);
                    await SendPacketAsync(0xC0, Array.Empty<byte>(), _cancellationToken).ConfigureAwait(false);
                }
            }
            catch (Exception) when (_cancellationToken.IsCancellationRequested) { }
            catch (Exception exception) { _owner.OnConnectionFailed(this, exception); }
        }

        private async Task WaitForSubscriptionAckAsync(ushort packetId, int topicCount, CancellationToken cancellationToken)
        {
            MqttPacket response;
            var deadline = MonotonicTime.UtcNow + _owner._operationTimeout;
            do
            {
                var remaining = deadline - MonotonicTime.UtcNow;
                if (remaining <= TimeSpan.Zero) throw new TimeoutException("Timed out waiting for the MQTT subscription acknowledgement.");
                response = await WaitForAsync(ReadPacketAsync(CancellationToken.None),
                    "receive the MQTT subscription acknowledgement", remaining, cancellationToken).ConfigureAwait(false);
                if ((response.Header >> 4) == 3)
                {
                    var message = ParsePublish(response);
                    var size = Utf8.GetByteCount(message.Topic) + Utf8.GetByteCount(message.Payload);
                    if (_pendingPublishes.Count >= MAX_PENDING_MESSAGES || size > MAX_PENDING_BYTES - _pendingPublishBytes)
                        throw new IOException("MQTT subscription delivery queue is full.");
                    _pendingPublishes.Enqueue(message);
                    _pendingPublishBytes += size;
                    // The broker need not wait for application delivery to receive its QoS1 ack.
                    await AcknowledgeAsync(message.PacketId, cancellationToken).ConfigureAwait(false);
                }
                else if ((response.Header >> 4) == 12)
                    await SendPacketAsync(0xD0, Array.Empty<byte>(), cancellationToken).ConfigureAwait(false);
            } while ((response.Header >> 4) != 9);

            if ((response.Header >> 4) != 9 || response.Body.Length < 3 ||
                ReadUInt16(response.Body, 0) != packetId || response.Body.Length != topicCount + 2)
            {
                throw new IOException("The MQTT broker returned an unexpected subscription response.");
            }

            for (var i = 2; i < response.Body.Length; i++)
            {
                if (response.Body[i] == 0x80)
                    throw new IOException("The MQTT broker rejected a topic subscription.");
                if (response.Body[i] > 2)
                    throw new IOException("The MQTT broker returned an invalid subscription quality of service.");
            }
        }

        public async Task SendPacketAsync(byte header, byte[] body, CancellationToken cancellationToken)
        {
            var packet = new MemoryStream();
            packet.WriteByte(header);
            WriteRemainingLength(packet, body.Length);
            packet.Write(body, 0, body.Length);
            var bytes = packet.ToArray();
            ThrowIfStopped();
            // The caller's token only decides how long to wait for the write gate. It is not passed to the write
            // itself: an interrupted write leaves the MQTT stream in an unknown state. Closing the connection
            // wakes the waiters as well, otherwise a send could wait for a gate nobody releases any more.
            using (var gateWait = CancellationTokenSource.CreateLinkedTokenSource(_cancellationToken, cancellationToken))
            {
                try { await _sendGate.WaitAsync(gateWait.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw ClosedException();
                }
            }

            Exception? failure = null;
            var reportFailure = false;
            try
            {
                // DISCONNECT may have been sent while this send waited for the gate.
                ThrowIfStopped();
                using var writeTimeout = new CancellationTokenSource(_owner._operationTimeout);
                using var writeCancellation = CancellationTokenSource.CreateLinkedTokenSource(
                    writeTimeout.Token, _cancellationToken);
                // On .NET Framework a started socket write ignores its token; closing the socket stops a stalled
                // write on every target framework.
                Exception? writeError = null;
                using (writeTimeout.Token.Register(() => _client.Close()))
                {
                    try
                    {
                        if (_owner.BeforePacketWriteAsync is { } beforeWrite)
                            await beforeWrite(header, writeCancellation.Token).ConfigureAwait(false);
                        await _stream.WriteAsync(bytes, 0, bytes.Length, writeCancellation.Token).ConfigureAwait(false);
                        await _stream.FlushAsync(writeCancellation.Token).ConfigureAwait(false);
                    }
                    catch (Exception exception) when (exception is IOException or ObjectDisposedException
                                                          or OperationCanceledException or SocketException)
                    {
                        writeError = exception;
                    }
                    finally { writeTimeout.CancelAfter(Timeout.Infinite); }
                }

                var stopped = Volatile.Read(ref _stopped) != 0;
                if (writeTimeout.IsCancellationRequested)
                {
                    // The write can observe cancellation before the socket-close callback runs. Close before
                    // releasing the gate so a later write cannot use a partially written MQTT stream.
                    _client.Close();
                    failure = new TimeoutException("Timed out while attempting to send an MQTT packet.", writeError);
                }
                else if (writeError is not null)
                {
                    failure = stopped ? ClosedException() : writeError;
                }
                reportFailure = !stopped;
            }
            finally
            {
                // Released before reporting the failure: the report closes the connection, and Dispose may be
                // waiting for this gate to send DISCONNECT.
                _sendGate.Release();
            }

            if (failure is null) return;
            if (reportFailure) _owner.OnConnectionFailed(this, failure);
            ExceptionDispatchInfo.Capture(failure).Throw();
        }

        private void ThrowIfStopped()
        {
            if (Volatile.Read(ref _stopped) != 0) throw ClosedException();
        }

        // A send that meets a closed connection reports the same failures as a send on the transport.
        private Exception ClosedException()
        {
            _owner.ThrowIfDisposed();
            return new InvalidOperationException($"MQTT connection to the gateway {_owner._ip}:{_owner._port} is lost, reconnecting.");
        }

        public Task AcknowledgeAsync(ushort? packetId, CancellationToken cancellationToken) =>
            packetId is ushort id
                ? SendPacketAsync(0x40, new[] { (byte)(id >> 8), (byte)id }, cancellationToken)
                : Task.CompletedTask;

        private async Task<MqttPacket> ReadPacketAsync(CancellationToken cancellationToken)
        {
            var header = await ReadByteAsync(cancellationToken).ConfigureAwait(false);
            var remainingLength = 0;
            var multiplier = 1;
            byte encodedLength;
            var lengthBytes = 0;
            do
            {
                encodedLength = await ReadByteAsync(cancellationToken).ConfigureAwait(false);
                lengthBytes++;
                if (lengthBytes == 4 && (encodedLength & 0x80) != 0)
                    throw new InvalidDataException("The MQTT packet has an invalid remaining length.");
                remainingLength += (encodedLength & 0x7F) * multiplier;
                multiplier *= 128;
            } while ((encodedLength & 0x80) != 0);

            if (remainingLength > _owner._maxPacketBytes)
                throw new InvalidDataException($"MQTT packet body exceeds the {_owner._maxPacketBytes}-byte limit.");
            var body = new byte[remainingLength];
            var offset = 0;
            while (offset < body.Length)
            {
                var read = await _stream.ReadAsync(body, offset, body.Length - offset, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                    throw new EndOfStreamException("The MQTT broker closed the connection.");
                offset += read;
            }
            return new MqttPacket(header, body);
        }

        private async Task<byte> ReadByteAsync(CancellationToken cancellationToken)
        {
            var read = await _stream.ReadAsync(_readByteBuffer, 0, 1, cancellationToken).ConfigureAwait(false);
            if (read == 0)
                throw new EndOfStreamException("The MQTT broker closed the connection.");
            return _readByteBuffer[0];
        }


        private async Task<T> WaitForAsync<T>(Task<T> task, string operation, TimeSpan? timeout,
            CancellationToken cancellationToken)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(_owner._lifetimeToken, cancellationToken);
            try
            {
                if (!await task.CompletesWithinAsync(timeout ?? _owner._operationTimeout, linked.Token).ConfigureAwait(false))
                    throw new TimeoutException($"Timed out while attempting to {operation}.");
            }
            catch (OperationCanceledException)
            {
                _owner._lifetimeToken.ThrowIfCancellationRequested();
                cancellationToken.ThrowIfCancellationRequested();
                throw;
            }
            return await task.ConfigureAwait(false);
        }
    }
}
