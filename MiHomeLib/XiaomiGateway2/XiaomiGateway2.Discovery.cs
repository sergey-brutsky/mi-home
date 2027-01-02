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
using MiHomeLib.MiioDevices.Internal;


namespace MiHomeLib.XiaomiGateway2;

public partial class XiaomiGateway2
{

    /// <summary>
    /// Completes when every sub-device has answered the read request, or has not after 3 attempts.
    /// Sub-devices are reported through OnDeviceDiscoveredAsync as their answers arrive;
    /// one that never answered appears later, with its next report or heartbeat.
    /// Throws TimeoutException if the gateway does not answer within 10 seconds,
    /// OperationCanceledException when the token is canceled,
    /// or ObjectDisposedException when the gateway is disposed before or during discovery.
    /// </summary>
    /// <param name="cancellationToken">Token used to cancel discovery.</param>
    public async Task DiscoverDevicesAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        using var discoveryCancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeToken, cancellationToken);
        var acquired = false;
        try
        {
            await _discoveryLock.WaitAsync(discoveryCancellation.Token).ConfigureAwait(false);
            acquired = true;
            lock (_notificationLock) _discoveryNotifications = new List<Task>();
            Volatile.Write(ref _messageBufferFailure, null);
            var discovery = new PendingDiscovery(discoveryCancellation.Token);
            lock (_ackLock)
            {
                _foreignAckPending = false;
                Volatile.Write(ref _asyncDiscovery, discovery);
            }

            SubscribeOnce();
            _messageTransport.SendDiscover();

            // The timeout covers only the gateway's answer, reading the devices is bounded by ReadAttempts
            if (!await WaitForDiscoveryAckAsync(discovery.Completion.Task, discoveryCancellation.Token).ConfigureAwait(false))
            {
                discoveryCancellation.Token.ThrowIfCancellationRequested();
                if (OnDiscoveryWaitExpiredAsync is { } expired) await expired().ConfigureAwait(false);
                // Once the handler has claimed the request, its reads own the linked token until completion.
                if (Interlocked.Exchange(ref _asyncDiscovery, null) is not null)
                    throw new TimeoutException($"Gateway did not answer the discovery request within {DiscoveryTimeout.TotalSeconds} seconds");
            }

            var readingDevices = await discovery.Completion.Task.ConfigureAwait(false);
            await readingDevices.ConfigureAwait(false);
            Task notifications;
            lock (_notificationLock)
            {
                notifications = Task.WhenAll(_discoveryNotifications!);
                _discoveryNotifications = null;
            }
            await notifications.CompletesWithinAsync(null, discoveryCancellation.Token).ConfigureAwait(false);
            discoveryCancellation.Token.ThrowIfCancellationRequested();
            await notifications.ConfigureAwait(false);
            ThrowIfMessageBufferFailed();
            discoveryCancellation.Token.ThrowIfCancellationRequested();
            await RemoveMissingDevicesAsync(discoveryCancellation.Token).ConfigureAwait(false);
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
                Interlocked.Exchange(ref _asyncDiscovery, null);
                lock (_notificationLock) _discoveryNotifications = null;
                _awaitedReads.Clear();
                _discoveryLock.Release();
            }
        }
    }

    /// <summary>
    /// Repeats the discovery request until the gateway answers or <see cref="DiscoveryTimeout"/> passes
    /// </summary>
    private async Task<bool> WaitForDiscoveryAckAsync(Task answer, CancellationToken cancellationToken)
    {
        var deadline = MonotonicTime.UtcNow + DiscoveryTimeout;
        while (true)
        {
            var remaining = deadline - MonotonicTime.UtcNow;
            if (remaining <= TimeSpan.Zero) return answer.IsCompleted;
            var wait = remaining < DiscoveryRepeatInterval ? remaining : DiscoveryRepeatInterval;
            if (await answer.CompletesWithinAsync(wait, cancellationToken).ConfigureAwait(false)) return true;
            if (wait == remaining) return answer.IsCompleted;

            _logger.LogDebug("Gateway 2 did not answer the discovery request, repeating it");
            try { _messageTransport.SendDiscover(); }
            catch (System.Net.Sockets.SocketException exception)
            {
                _logger.LogDebug(exception, "Could not repeat the Gateway 2 discovery request.");
            }
        }
    }

    /// <summary>
    /// Sends read requests with short pauses and repeats them for the devices that have not answered
    /// </summary>
    private async Task ReadDevicesAsync(IReadOnlyList<string> sids, string consequence, CancellationToken cancellationToken)
    {
        foreach (var sid in sids) _awaitedReads[sid] = 0;

        for (var attempt = 1; attempt <= ReadAttempts; attempt++)
        {
            ThrowIfMessageBufferFailed();
            cancellationToken.ThrowIfCancellationRequested();
            var unanswered = sids.Where(_awaitedReads.ContainsKey).ToList();
            if (unanswered.Count == 0) return;

            if (attempt > 1)
                _logger.LogDebug("{Count} device(s) did not answer the read request, repeating it (attempt {Attempt} of {Attempts})",
                    unanswered.Count, attempt, ReadAttempts);

            var allAnswered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Volatile.Write(ref _allReadsAnswered, allAnswered);

            for (var i = 0; i < unanswered.Count; i++)
            {
                ThrowIfMessageBufferFailed();
                if (i > 0) await Task.Delay(ReadDeviceInterval, cancellationToken).ConfigureAwait(false);

                cancellationToken.ThrowIfCancellationRequested();
                _messageTransport.SendRead(unanswered[i]);
            }

            if (!sids.Any(_awaitedReads.ContainsKey)) return;

            await Task.WhenAny(allAnswered.Task, ReadAnswerDelay(ReadAnswerTimeout, cancellationToken)).ConfigureAwait(false);
            ThrowIfMessageBufferFailed();
        }

        cancellationToken.ThrowIfCancellationRequested();
        foreach (var sid in sids)
        {
            if (_awaitedReads.TryRemove(sid, out _))
                _logger.LogWarning("Device '{Sid}' did not answer the read request after {Attempts} attempts, {Consequence}",
                    sid, ReadAttempts, consequence);
        }
    }

    // Reports sent while the gateway was out of reach are lost, so the state of its devices is read again.
    private async Task RefreshDevicesAsync()
    {
        try
        {
            // Discovery reads devices as well and keeps the list of unanswered requests.
            await _discoveryLock.WaitAsync(_lifetimeToken).ConfigureAwait(false);
            try
            {
                Volatile.Write(ref _messageBufferFailure, null);
                var sids = _devices.ToList().Where(device => device.HasReadableGateway2State)
                    .Select(device => device.DeviceId).ToList();
                await ReadDevicesAsync(sids, "its state is updated by its next report", _lifetimeToken).ConfigureAwait(false);
            }
            finally
            {
                _awaitedReads.Clear();
                _discoveryLock.Release();
            }
        }
        catch (OperationCanceledException) when (_lifetimeToken.IsCancellationRequested) { }
        catch (ObjectDisposedException) when (_lifetimeToken.IsCancellationRequested) { }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Could not read the state of devices after Gateway 2 became available again.");
        }
    }

    private void OnReadAnswered(string sid)
    {
        if (_awaitedReads.TryRemove(sid, out _) && _awaitedReads.IsEmpty)
            Volatile.Read(ref _allReadsAnswered)?.TrySetResult(true);
    }

    // Subscribed once: a repeated discovery must not process every message twice
    private void SubscribeOnce()
    {
        lock (_messagesLock)
        {
            _lifetimeToken.ThrowIfCancellationRequested();
            if (_subscribed) return;
            _messageLoop = Task.Run(() => ProcessMessagesAsync(_lifetimeToken));
            _host.StartAvailabilityLoop(_lifetimeToken, CheckOwnAvailability);
            _messageTransport.OnMessageReceived += OnMessageReceived;
            _subscribed = true;
        }
    }

    private void OnMessageReceived(string str, IPAddress? source)
    {
        lock (_messagesLock)
        {
            if (_lifetimeToken.IsCancellationRequested) return;
            var bytes = System.Text.Encoding.UTF8.GetByteCount(str);
            if (!_messages.TryEnqueue((str, source, DateTime.UtcNow), bytes))
            {
                var failure = new System.IO.IOException("Gateway2 message buffer is full. Reports were lost; retry discovery.");
                Volatile.Write(ref _messageBufferFailure, failure);
                Volatile.Read(ref _asyncDiscovery)?.Completion.TrySetException(failure);
                Volatile.Read(ref _allReadsAnswered)?.TrySetResult(true);
                _logger.LogWarning("Gateway2 message buffer is full; incoming message was dropped.");
                MiHomeMetrics.RecordMessageDropped("XiaomiGateway2", "buffer_full");
                return;
            }
            _messagesAvailable.Release();
            MiHomeMetrics.RecordMessageReceived("XiaomiGateway2");
        }
    }

    private async Task ProcessMessagesAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                await _messagesAvailable.WaitAsync(cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                (string Text, IPAddress? Source, DateTime ReceivedAt) message;
                lock (_messagesLock)
                {
                    if (!_messages.TryDequeue(out message)) continue;
                }
                Task? processing = null;
                MessageReception.Run(message.ReceivedAt, () => processing = HandleMessageAsync(message.Text, message.Source));
                await processing!.ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
    }

    private void ThrowIfMessageBufferFailed()
    {
        if (Volatile.Read(ref _messageBufferFailure) is Exception failure) throw failure;
    }

    private async Task HandleMessageAsync(string str, IPAddress? source)
    {
        try
        {
            _logger.LogDebug("{Message}", str);

            var cmd = Gateway2Message.Parse(str);

            if (cmd.Type == Gateway2MessageType.Unknown)
            {
                // Requests from this library and other clients come back through the multicast group.
                if (cmd.Command is "get_id_list" or "read" or "write") return;

                MiHomeMetrics.RecordMessageDropped("XiaomiGateway2", "malformed");
                _logger.Log(_unknownCommands.LevelFor(cmd.Command), "Command '{Command}' is not a response command, skipping it", cmd.Command);
                return;
            }

            if (cmd.Type == Gateway2MessageType.WriteAck)
            {
                if (!IsOwnDevice(cmd.Sid!, source))
                {
                    _logger.LogDebug("Ignoring a write acknowledgement of device '{Sid}' from {Source}: it belongs to another gateway.", cmd.Sid, source);
                    return;
                }

                using var acknowledgement = JsonDocument.Parse(cmd.Data!);
                var data = acknowledgement.RootElement;
                if (data.ValueKind != JsonValueKind.Object)
                    throw new JsonException($"Write acknowledgement for device '{cmd.Sid}' must contain an object.");
                if (data.TryGetProperty("error", out var error) && error.ValueKind != JsonValueKind.Null)
                {
                    if (error.ToString().IndexOf("key", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        Volatile.Write(ref _developerKeyRejected, 1);
                        _logger.LogWarning("Gateway 2 rejected the write key for device '{Sid}'. The developer key will be requested again with the next command.", cmd.Sid);
                    }
                    _logger.LogError("Gateway2 write failed for device '{Sid}' with error {Error}.", cmd.Sid, error.ToString());
                }
                else
                    _logger.LogDebug("Received write acknowledgement for device '{Sid}'.", cmd.Sid);
                // A write_ack can contain the preceding state. Only reports and reads update device state.
                return;
            }

            if (cmd.Type == Gateway2MessageType.GetIdListAck)
            {
                if ((Sid ?? _gatewaySid) is string expectedSid && expectedSid != cmd.Sid)
                {
                    _logger.LogWarning("Discovered gateway with sid '{Sid}', but expected gateway must be with sid '{ExpectedSid}'. Skipping it...", cmd.Sid, expectedSid);
                    return;
                }

                lock (_ackLock)
                {
                    if (Sid is null && _gatewaySid is null && IPAddress.TryParse(_miioTransport.Ip, out var expected)
                        && !expected.Equals(source))
                    {
                        if (!_foreignAckPending && _asyncDiscovery is { } pending)
                        {
                            _foreignAckPending = true;
                            _ = AcceptForeignAckAsync(pending, cmd, source);
                        }
                    }
                    else AcceptDiscoveryAck(cmd, source);
                }
                return;
            }

            var processing = ProcessAndAcknowledgeAsync(cmd, source);
            // State is applied synchronously. Gateway events and discovery subscribers may await
            // other reports, so their completion must not hold up the message queue.
            if (processing.IsCompleted)
                await processing!.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_lifetimeToken.IsCancellationRequested) { }
        catch (JsonException e)
        {
            MiHomeMetrics.RecordMessageDropped("XiaomiGateway2", "malformed");
            _logger.LogError(e, "Unexpected error");
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Unexpected error");
        }
    }

    private async Task ProcessAndAcknowledgeAsync(Gateway2Message cmd, IPAddress? source)
    {
        Task notification = Task.CompletedTask;
        try { notification = ProcessDeviceMessage(cmd, source); }
        catch (OperationCanceledException) when (_lifetimeToken.IsCancellationRequested) { }
        catch (JsonException exception)
        {
            MiHomeMetrics.RecordMessageDropped("XiaomiGateway2", "malformed");
            _logger.LogError(exception, "Unexpected error");
        }
        catch (Exception exception) { _logger.LogError(exception, "Unexpected error"); }
        if (cmd.Type == Gateway2MessageType.ReadAck) OnReadAnswered(cmd.Sid!);

        try { await notification.ConfigureAwait(false); }
        catch (OperationCanceledException) when (_lifetimeToken.IsCancellationRequested) { }
        catch (JsonException exception)
        {
            MiHomeMetrics.RecordMessageDropped("XiaomiGateway2", "malformed");
            _logger.LogError(exception, "Unexpected error");
        }
        catch (Exception exception) { _logger.LogError(exception, "Unexpected error"); }
    }

    // Gateway 2 devices share one multicast group.
    private bool IsOwnDevice(string sid, IPAddress? source)
    {
        if (source is null || _devices.Contains(sid)) return true;
        if (Volatile.Read(ref _gatewayDeviceSids)?.Contains(sid) == true) return true;
        var expected = Volatile.Read(ref _gatewaySource)
            ?? (IPAddress.TryParse(_miioTransport.Ip, out var configured) ? configured : null);
        return expected is null || expected.Equals(source);
    }

    private Task ProcessDeviceMessage(Gateway2Message cmd, IPAddress? source)
    {
        if (cmd.Model == GATEWAY_SUB_DEVICE_MODEL)
        {
            ProcessGatewayMessage(cmd, source);
            return Task.CompletedTask;
        }

        if (!IsOwnDevice(cmd.Sid!, source))
        {
            MiHomeMetrics.RecordMessageDropped("XiaomiGateway2", "foreign_gateway");
            _logger.LogDebug("Ignoring a message of device '{Sid}' from {Source}: it belongs to another gateway.", cmd.Sid, source);
            return Task.CompletedTask;
        }

        if (!ProtocolDeviceRegistry.IsSupported(DeviceProtocol.XiaomiGateway2, cmd.Model))
        {
            MiHomeMetrics.RecordMessageDropped("XiaomiGateway2", "unsupported_model");
            _logger.Log(_unsupportedModels.LevelFor(cmd.Model ?? string.Empty),
                "Model '{Model}' is not supported, please contribute to support", cmd.Model);
            return Task.CompletedTask;
        }

        _lifetimeToken.ThrowIfCancellationRequested();
        _devices.TryGet(cmd.Sid!, out var device);
        var discovered = device is null;
        if (discovered)
        {
            if (!ProtocolDeviceRegistry.TryCreate(DeviceProtocol.XiaomiGateway2, cmd.Model, cmd.Sid!,
                cmd.ShortId, _gatewayLoggerFactory, out device))
                throw new InvalidOperationException($"No XiaomiGateway2 adapter is registered for model '{cmd.Model}'.");
            try
            {
                device.MarkMessageReceived(MessageReception.UtcNow);
                device.ParseData(cmd.Data!);
                if (device is IProtocolMappedGateway2ManageableDevice manageable)
                    manageable.SetGateway2Writer(this);
                device.EventSink = RaiseDeviceEventAsync;
                device.EventOwner = this;
                device.MarkAdded(MessageReception.UtcNow);
                _devices.Add(cmd.Sid!, device, _lifetimeToken);
            }
            catch (Exception failure)
            {
                ResourceCleanup.PreserveFailure(failure, device.Dispose);
                throw;
            }
        }
        else
        {
            device!.MarkMessageReceived(MessageReception.UtcNow);
            if (cmd.Type == Gateway2MessageType.ReadAck) device.ParseReadAnswer(cmd.Data!);
            else device.ParseData(cmd.Data!);
        }
        if (!discovered) return Task.CompletedTask;
        var handlers = OnDeviceDiscoveredAsync;
        var notification = AsyncEvents.InvokeAsync(handlers, handler => handler(device),
            exception => _logger.LogError(exception, "Device discovery subscriber failed."), _lifetimeToken, this);
        lock (_notificationLock) _discoveryNotifications?.Add(notification);
        return notification;
    }

    private Task RaiseDeviceEventAsync(DeviceEvent deviceEvent) =>
        _host.RaiseDeviceEventAsync(OnDeviceEventAsync, deviceEvent);

    internal void CheckAvailability()
    {
        if (_lifetimeToken.IsCancellationRequested) return;
        _host.CheckDeviceAvailability();
        CheckOwnAvailability();
    }

    private void CheckOwnAvailability()
    {
        try { CheckGatewayAvailability(UtcNow()); }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to check availability for Gateway 2.");
        }
        if (IsAvailable == false) RestoreMulticast();
    }

    // The system can drop multicast group membership silently when the network goes down.
    private void RestoreMulticast()
    {
        try
        {
            _messageTransport.RejoinGroup();
            if (Sid is { } sid) _messageTransport.SendRead(sid);
        }
        catch (Exception exception) when (exception is System.Net.Sockets.SocketException or ObjectDisposedException)
        {
            _logger.LogDebug(exception, "Could not join the Gateway 2 multicast group again.");
        }
    }

    private void CheckGatewayAvailability(DateTime nowUtc)
    {
        var becameUnavailable = false;
        lock (_gatewayAvailabilityLock)
        {
            if (Volatile.Read(ref _gatewayAvailabilityState) != 1 ||
                _lastGatewayMessageUtc is not { } lastMessageUtc ||
                nowUtc - lastMessageUtc <= GatewayAvailabilityTimeout)
                return;

            becameUnavailable = Interlocked.CompareExchange(ref _gatewayAvailabilityState, 0, 1) == 1;
        }

        if (becameUnavailable)
            _ = _host.EventTasks.Run(() => AsyncEvents.InvokeAsync(OnAvailabilityChangedAsync,
                handler => handler(new ValueChange<bool>(true, false, MessageReception.UtcNow)),
                exception => _logger.LogError(exception, "Gateway availability subscriber failed."), this));
    }

    // miIO commands follow the gateway to its new address.
    private void RememberGatewaySource(IPAddress? source)
    {
        Volatile.Write(ref _gatewaySource, source);
        if (source is not null && _miioTransport is MiioTransport transport) transport.OfferAddress(source);
    }

    // The gateway reports its own state the same way as its sub-devices, under the model "gateway"
    private void ProcessGatewayMessage(Gateway2Message cmd, IPAddress? source)
    {
        // Other gateways in the same multicast group report themselves as well
        var expectedSid = Sid ?? _gatewaySid;
        if (expectedSid is null)
        {
            _logger.LogDebug("Ignoring gateway message from '{Sid}' before discovery.", cmd.Sid);
            return;
        }
        if (cmd.Sid != expectedSid) return;
        if (source is not null) RememberGatewaySource(source);

        var raiseAvailabilityEvent = false;
        lock (_gatewayAvailabilityLock)
        {
            _lastGatewayMessageUtc = MonotonicTime.FromWallClock(MessageReception.UtcNow);
            var state = Volatile.Read(ref _gatewayAvailabilityState);
            if (state < 0)
                Interlocked.CompareExchange(ref _gatewayAvailabilityState, 1, -1);
            else if (state == 0)
                raiseAvailabilityEvent = Interlocked.CompareExchange(ref _gatewayAvailabilityState, 1, 0) == 0;
        }
        if (raiseAvailabilityEvent)
        {
            _ = _host.EventTasks.Run(() => AsyncEvents.InvokeAsync(OnAvailabilityChangedAsync,
                handler => handler(new ValueChange<bool>(false, true, MessageReception.UtcNow)),
                exception => _logger.LogError(exception, "Gateway availability subscriber failed."), this));
            _ = _host.EventTasks.Run(() => Task.Run(RefreshDevicesAsync));
        }

        // The heartbeat carries the token for write commands
        if (cmd.Token is not null) _messageTransport.Token = cmd.Token;

        using var data = JsonDocument.Parse(cmd.Data!);
        foreach (var property in data.RootElement.EnumerateObject())
        {
            var value = property.Value;
            switch (property.Name)
            {
                case "illumination" when value.TryGetInt32(out var illumination):
                    var oldIllumination = Illumination;
                    Illumination = illumination;
                    _ = RaiseGatewayEvent(OnIlluminationChangeAsync, new ValueChange<int>(oldIllumination, illumination, MessageReception.UtcNow));
                    break;
                case "rgb" when value.TryGetInt32(out var rgb):
                    var oldRgb = Rgb;
                    Rgb = rgb;
                    _ = RaiseGatewayEvent(OnRgbChangeAsync, new ValueChange<int>(oldRgb, rgb, MessageReception.UtcNow));
                    break;
                case "proto_version":
                    ProtoVersion = value.GetString();
                    break;
                case "ip":
                    Ip = value.GetString();
                    break;
                default:
                    _logger.Log(_unsupportedGatewayProperties.LevelFor(property.Name),
                        "Gateway property '{Property}' is not supported yet. Please contribute to support.", property.Name);
                    break;
            }
        }
    }

    // A failing user handler must not stop processing the gateway messages
    private Task RaiseGatewayEvent<T>(Func<T, Task> handlers, T value) =>
        _host.EventTasks.Run(() => AsyncEvents.InvokeAsync(handlers, handler => handler(value),
            exception => _logger.LogError(exception, "Processing an event of the gateway failed"), this));


    private async Task AcceptForeignAckAsync(PendingDiscovery pending, Gateway2Message ack, IPAddress? source)
    {
        try
        {
            await Task.Delay(ForeignAckGracePeriod, _lifetimeToken).ConfigureAwait(false);
            lock (_ackLock)
            {
                // A timer left over from an earlier discovery must never claim a newer request.
                if (!ReferenceEquals(pending, _asyncDiscovery)) return;
                _logger.LogWarning("Gateway 2 with sid '{Sid}' answered discovery from {Source}, not from the configured address {Ip}. If several Gateway 2 devices are on this network, set GatewaySid to choose one.",
                    ack.Sid, source, _miioTransport.Ip);
                AcceptDiscoveryAck(ack, source);
            }
        }
        catch (OperationCanceledException) when (_lifetimeToken.IsCancellationRequested) { }
        catch (Exception exception) { _logger.LogError(exception, "Unexpected error"); }
    }

    // A device is removed when two lists in a row do not contain it and it has sent nothing in between.
    private async Task RemoveMissingDevicesAsync(CancellationToken cancellationToken)
    {
        var listed = Volatile.Read(ref _gatewayDeviceSids)!;
        var missing = _devices.ToList().Where(device => !listed.Contains(device.DeviceId))
            .Select(device => (Device: device, LastMessage: device.LastTimeMessageReceived)).ToList();
        if (missing.Count == 0) return;

        await Task.Delay(RemovalConfirmationDelay, cancellationToken).ConfigureAwait(false);
        var confirmation = new TaskCompletionSource<HashSet<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        Volatile.Write(ref _confirmationList, confirmation);
        try
        {
            _messageTransport.SendDiscover();
            if (!await WaitForDiscoveryAckAsync(confirmation.Task, cancellationToken).ConfigureAwait(false))
            {
                _logger.LogDebug("Gateway 2 did not confirm its device list, no device is removed.");
                return;
            }
        }
        catch (System.Net.Sockets.SocketException exception)
        {
            _logger.LogDebug(exception, "Could not request the Gateway 2 device list again, no device is removed.");
            return;
        }
        finally { Volatile.Write(ref _confirmationList, null); }

        var confirmed = await confirmation.Task.ConfigureAwait(false);
        foreach (var (device, lastMessage) in missing)
        {
            if (confirmed.Contains(device.DeviceId) || device.LastTimeMessageReceived != lastMessage ||
                !_devices.Remove(device)) continue;
            _logger.LogInformation("Device '{Sid}' is no longer paired with the gateway and has been removed.", device.DeviceId);
            await _host.RaiseDeviceRemovedAsync(OnDeviceRemovedAsync, device)
                .CompletesWithinAsync(null, cancellationToken).ConfigureAwait(false);
        }
    }

    private static List<string> ReadDeviceSids(Gateway2Message ack) =>
        [ack.Sid!, .. JsonNode.Parse(ack.Data!)!.AsArray().Select(x => x!.ToString()!)];

    private void AcceptDiscoveryAck(Gateway2Message ack, IPAddress? source)
    {
        var asyncDiscovery = Interlocked.Exchange(ref _asyncDiscovery, null);
        if (asyncDiscovery is null)
        {
            var confirmation = Volatile.Read(ref _confirmationList);
            confirmation?.TrySetResult(new HashSet<string>(ReadDeviceSids(ack), StringComparer.Ordinal));
            return;
        }
        Task readingDevices;

        try
        {
            _messageTransport.Token = ack.Token;
            Sid = ack.Sid;

            // the gateway itself is read first, then its sub-devices
            var sids = ReadDeviceSids(ack);
            Volatile.Write(ref _gatewayDeviceSids, new HashSet<string>(sids, StringComparer.Ordinal));
            RememberGatewaySource(source);
            readingDevices = ReadDevicesAsync(sids, "it will appear with its next report or heartbeat", asyncDiscovery.Token);
        }
        catch (Exception e)
        {
            asyncDiscovery.Completion.TrySetException(e);
            throw;
        }

        asyncDiscovery.Completion.TrySetResult(readingDevices);
    }
}
