using MiHomeLib.XiaomiGateway2;
using MiHomeLib.Helpers;
using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

[assembly: InternalsVisibleTo("MiHomeUnitTests")]
[assembly: InternalsVisibleTo("MiHomeBenchmarks")]
[assembly: InternalsVisibleTo("MiHomeSetup")]
[assembly: InternalsVisibleTo("TrimSmokeTests")]
// Lets Moq mock internal interfaces such as IGateway2Transport in the tests
[assembly: InternalsVisibleTo("DynamicProxyGenAssembly2")]

namespace MiHomeLib.MiioDevices.Internal;

internal partial class MiioTransport : IMiioTransport, IMiioRequests
{
    private volatile string _ip;
    private readonly string _token;
    private readonly UdpClient _udpClient;
    private readonly SemaphoreSlim _requests = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private readonly CancellationToken _lifetimeToken;
    private int _disposed;
    // Changed only while the request queue is held.
    private IPEndPoint _endpoint;
    // Unlike initialPacket, the id survives a timeout: it proves that a new address belongs to the same device.
    private uint? _knownDeviceId;
    private IPEndPoint? _offeredEndpoint;
    private IPEndPoint? _rejectedEndpoint;
    private const int OfferedAddressAttempts = 2;
    private const int HELLO_LENGTH = 32;
    // Added to the request id of every repeated attempt: some devices ignore a request whose id they have already seen
    private const int RETRY_ID_STEP = 1_000_000;
    private const string HELLO_REQUEST = "21310020ffffffffffffffffffffffffffffffffffffffffffffffffffffffff";

    private MiioPacket? initialPacket;
    // Ids of requests sent through RequestAsync. They start far from the small ids devices number their own messages with
    private int _requestId = 100_000;
    private int _gateway2RequestId;
    // Used by MiHomeSetup for the legacy gateway command exchange. Other clients keep the default format.
    internal bool UseGateway2RequestFormat { get; set; }

    internal static int NextGateway2RequestId(ref int counter) => (int)((uint)(Interlocked.Increment(ref counter) - 1) % 9998) + 1;

    internal static string FormatGateway2Request(JsonNode request)
    {
        // Match python-miio's json.dumps separators without modifying string values.
        if (request is JsonObject obj)
            return "{" + string.Join(", ", obj.Select(item => JsonSerializer.Serialize(item.Key, MiHomeJsonContext.Default.String) + ": " +
                (item.Value is null ? "null" : FormatGateway2Request(item.Value)))) + "}";
        if (request is JsonArray array)
            return "[" + string.Join(", ", array.Select(item => item is null ? "null" : FormatGateway2Request(item))) + "]";
        return request.ToJsonString();
    }
    private readonly MiioCipher _cipher;
    // Device clock: the last stamp the device sent and when it was received. Requests carry this stamp plus the time passed since,
    // a stamp that stays at the hello value is rejected by some devices after a while
    private uint _deviceStamp;
    private readonly System.Diagnostics.Stopwatch _sinceDeviceStamp = new();
    // A receive that outlived the wait of an earlier attempt; it is reused, so its datagram is not lost
    private Task<UdpReceiveResult>? _pendingReceive;
    internal uint? DeviceId => initialPacket?.DeviceId;
    public string Ip => _ip;
    public string Token => _token;

    /// <summary>
    /// How long to wait for hello and a command together, including repeated attempts. Starts after acquiring the request queue.
    /// </summary>
    internal TimeSpan ResponseTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How long to wait for the answer to one attempt before the request is sent again.
    /// UDP datagrams get lost, so a lost request is repeated instead of waiting the whole <see cref="ResponseTimeout"/>
    /// </summary>
    internal TimeSpan AttemptTimeout { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>Maximum wait for a fresh hello before a retry. The previous hello is reused if the device does not reply.</summary>
    internal TimeSpan HelloRefreshTimeout { get; set; } = TimeSpan.FromMilliseconds(500);

    internal Func<DateTime> GetUtcNow { get; set; } = () => MonotonicTime.UtcNow;
    internal Func<TimeSpan, CancellationToken, Task> WaitForReceiveTimeoutAsync { get; set; } = Task.Delay;

    public MiioTransport(string ip, string token, int port = 54321)
    {
        _lifetimeToken = _lifetime.Token;
        _ip = ip ?? throw new ArgumentNullException(nameof(ip), "IP of device must be provided");
        _token = token ?? throw new ArgumentNullException(nameof(token), "Token for device communication must be provided");
        _cipher = new MiioCipher(token);

        _endpoint = new IPEndPoint(IPAddress.Parse(ip), port);
        _udpClient = new UdpClient();
    }

    private TimeoutException CreateTimeoutException(int attempts) =>
        new($"Device '{_endpoint.Address}' did not respond within {ResponseTimeout.TotalSeconds} seconds ({attempts} attempts). " +
            $"Make sure the device is powered on, reachable from this machine (the same network/subnet) " +
            $"and UDP port {_endpoint.Port} is not blocked by a firewall or VPN.");

    internal static async Task<List<(string ip, string type, string serial, string token)>> SendDiscoverMessageAsync(
        IPEndPoint destination, TimeSpan receiveTimeout, CancellationToken cancellationToken = default,
        IPAddress? stopAfterReplyFrom = null, TimeSpan? repeatInterval = null)
    {
        if (receiveTimeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(receiveTimeout));
        cancellationToken.ThrowIfCancellationRequested();
        using var socket = new UdpClient(new IPEndPoint(IPAddress.Any, 0));
        socket.EnableBroadcast = true;
        var hello = HELLO_REQUEST.ToByteArray();
        await socket.SendAsync(hello, hello.Length, destination).ConfigureAwait(false);
        using var timeoutCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var deadline = Task.Delay(receiveTimeout, timeoutCancellation.Token);
        var repeat = repeatInterval is { } first ? Task.Delay(first, timeoutCancellation.Token) : null;
        var devices = new List<(string ip, string type, string serial, string token)>();
        var seen = new HashSet<(string, string, string, string)>();
        Task<UdpReceiveResult>? pendingReceive = null;
        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                pendingReceive ??= socket.ReceiveAsync();
                var completed = await (repeat is null
                    ? Task.WhenAny(pendingReceive, deadline)
                    : Task.WhenAny(pendingReceive, deadline, repeat)).ConfigureAwait(false);
                if (completed == repeat && !timeoutCancellation.IsCancellationRequested)
                {
                    // The hello or its answer may have been lost. Keep the receive pending.
                    await socket.SendAsync(hello, hello.Length, destination).ConfigureAwait(false);
                    repeat = Task.Delay(repeatInterval!.Value, timeoutCancellation.Token);
                    continue;
                }
                if (completed != pendingReceive)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    // Closing the socket releases the outstanding receive on every target framework.
                    socket.Close();
                    try { await pendingReceive.ConfigureAwait(false); }
                    catch (SocketException) { }
                    catch (ObjectDisposedException) { }
                    pendingReceive = null;
                    break;
                }
                var received = await pendingReceive.ConfigureAwait(false);
                pendingReceive = null;
                try
                {
                    var packet = new MiioPacket(received.Buffer);
                    var device = (received.RemoteEndPoint.Address.ToString(), packet.GetDeviceType(), packet.GetSerial(), packet.GetChecksum());
                    if (seen.Add(device)) devices.Add(device);
                    // The caller waits for one device only: its reply ends the collection early.
                    if (stopAfterReplyFrom is not null && received.RemoteEndPoint.Address.Equals(stopAfterReplyFrom)) break;
                }
                catch (InvalidDataException) { }
                if (deadline.IsCompleted) break;
            }
        }
        catch (SocketException) { }
        finally
        {
            timeoutCancellation.Cancel();
            socket.Close();
            if (pendingReceive is not null)
            {
                try { await pendingReceive.ConfigureAwait(false); }
                catch (SocketException) { }
                catch (ObjectDisposedException) { }
            }
        }
        return devices;
    }

    public Task<string> SendMessageAsync(string msg)
    {
        var request = JsonNode.Parse(msg) as JsonObject;
        var requestId = request?["id"] is JsonValue idValue && idValue.TryGetValue<int>(out var id) ? id : (int?)null;
        return SendRequestAsync(msg, request, requestId, null, MiioRetry.ForMethod(
            request?["method"] is JsonValue methodValue && methodValue.TryGetValue<string>(out var method) ? method : null),
            CancellationToken.None);
    }

    public Task<string> RequestAsync(string method, object parameters, MiioRetryPolicy retryPolicy)
        => RequestAsync(method, parameters, retryPolicy, CancellationToken.None);

    public Task<string> RequestAsync(string method, object parameters, MiioRetryPolicy retryPolicy, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var id = UseGateway2RequestFormat ? NextGateway2RequestId(ref _gateway2RequestId) : Interlocked.Increment(ref _requestId);
        var request = new JsonObject
        {
            ["id"] = id,
            ["method"] = method,
            ["params"] = MiioParameters.ToNode(parameters)?.DeepClone(),
        };
        return SendRequestAsync(UseGateway2RequestFormat ? FormatGateway2Request(request) : request.ToJsonString(), request, id, null, retryPolicy, cancellationToken);
    }

    private async Task<string> SendRequestAsync(string msg, JsonObject? request, int? requestId, int? attemptLimit,
        MiioRetryPolicy retryPolicy, CancellationToken cancellationToken)
    {
        if (Volatile.Read(ref _disposed) != 0) throw new ObjectDisposedException(nameof(MiioTransport));
        using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeToken, cancellationToken);
        var effectiveToken = linkedCancellation.Token;
        var acquired = false;
        try
        {
            await _requests.WaitAsync(effectiveToken).ConfigureAwait(false);
            acquired = true;
            effectiveToken.ThrowIfCancellationRequested();
            await MoveToOfferedEndpointAsync(effectiveToken).ConfigureAwait(false);
            return await ExchangeAsync(msg, request, requestId, attemptLimit, retryPolicy, effectiveToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception) when (_lifetimeToken.IsCancellationRequested)
        {
            // Only Dispose cancels the lifetime token; the caller did not ask for cancellation.
            throw new ObjectDisposedException(nameof(MiioTransport));
        }
        catch (OperationCanceledException) when (effectiveToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(effectiveToken);
        }
        catch (TimeoutException)
        {
            initialPacket = null;
            Volatile.Write(ref _rejectedEndpoint, null);
            _deviceStamp = 0;
            _sinceDeviceStamp.Reset();
            throw;
        }
        finally
        {
            if (acquired) _requests.Release();
        }
    }

    /// <summary>
    /// Remembers an address the device was seen at. The next request moves there if the device answers a hello from it.
    /// </summary>
    internal void OfferAddress(IPAddress address) => OfferEndpoint(new IPEndPoint(address, Volatile.Read(ref _endpoint).Port));

    internal void OfferEndpoint(IPEndPoint endpoint)
    {
        if (endpoint.Equals(Volatile.Read(ref _endpoint)))
            Volatile.Write(ref _offeredEndpoint, null);
        else if (!endpoint.Equals(Volatile.Read(ref _rejectedEndpoint)))
            Volatile.Write(ref _offeredEndpoint, endpoint);
    }

    private async Task MoveToOfferedEndpointAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _offeredEndpoint, null) is not { } offered || offered.Equals(_endpoint)) return;

        var previous = _endpoint;
        var moved = false;
        Volatile.Write(ref _endpoint, offered);
        try
        {
            var bytes = HELLO_REQUEST.ToByteArray();
            for (var attempt = 0; attempt < OfferedAddressAttempts && !moved; attempt++)
            {
                try { await _udpClient.SendAsync(bytes, bytes.Length, offered).ConfigureAwait(false); }
                catch (SocketException) { break; } // no route to the offered address
                var end = GetUtcNow() + HelloRefreshTimeout;
                while (!moved && await ReceiveUntilAsync(end, cancellationToken).ConfigureAwait(false) is { } received)
                {
                    if (received.Length != HELLO_LENGTH) continue;
                    MiioPacket hello;
                    try { hello = new MiioPacket(received); }
                    catch (InvalidDataException) { continue; }
                    if (_knownDeviceId is { } known && hello.DeviceId != known) continue;
                    RememberHello(hello);
                    _ip = offered.Address.ToString();
                    moved = true;
                }
            }
        }
        finally
        {
            Volatile.Write(ref _rejectedEndpoint, moved ? null : offered);
            if (!moved) Volatile.Write(ref _endpoint, previous);
        }
    }

    private void RememberHello(MiioPacket hello)
    {
        initialPacket = hello;
        _knownDeviceId = hello.DeviceId;
        RememberDeviceStamp(hello.Stamp);
    }

    private async Task<string> ExchangeAsync(string msg, JsonObject? request, int? requestId, int? attemptLimit,
        MiioRetryPolicy retryPolicy, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var method = request?["method"] is JsonValue methodValue &&
            methodValue.TryGetValue<string>(out var methodName) ? methodName : "raw";
        var outcome = "error";
        try
        {
            var deadline = GetUtcNow() + ResponseTimeout;
            await SendHelloPacketIfNeededAsync(deadline, cancellationToken).ConfigureAwait(false);

            var repeat = retryPolicy == MiioRetryPolicy.SafeToRepeat;
            if (!repeat) attemptLimit = 1;
            var sentIds = new HashSet<int>();
            var attempts = 0;
            // A response that fails the checksum usually means a wrong token. It is kept to be reported
            // if no valid response arrives, so a single corrupted datagram does not fail the request.
            Exception? invalidResponse = null;

            string? ReadResponse(byte[] received)
            {
                if (received.Length <= HELLO_LENGTH) return null; // a late answer to the hello

                MiioPacket packet;
                try { packet = new MiioPacket(received); }
                catch (InvalidDataException) { return null; } // not a miio packet: wrong magic or length

                string response;
                try { response = packet.GetResponseData(_cipher); }
                catch (Exception exception) when (exception is InvalidDataException or CryptographicException)
                {
                    invalidResponse = exception;
                    return null;
                }
                if (!TryReadResponseId(response, out var responseId)) return null;
                // A numbered request requires an actual matching id, including ids of its earlier attempts.
                // Raw requests deliberately sent without an id retain compatibility with unnumbered object responses.
                if (requestId.HasValue && (!responseId.HasValue || !sentIds.Contains(responseId.Value))) return null;
                RememberDeviceStamp(packet.Stamp);
                return response;
            }

            while (GetUtcNow() < deadline && (!attemptLimit.HasValue || attempts < attemptLimit.Value))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (attempts > 0)
                {
                    if (await RefreshHelloAsync(deadline, ReadResponse, cancellationToken).ConfigureAwait(false) is { } late)
                    {
                        outcome = "success";
                        return late;
                    }
                    if (GetUtcNow() >= deadline) break;
                }

                var text = msg;
                if (requestId is not null)
                {
                    var attemptId = attempts > 0 && UseGateway2RequestFormat
                        ? NextGateway2RequestId(ref _gateway2RequestId) : unchecked(requestId.Value + attempts * RETRY_ID_STEP);
                    sentIds.Add(attemptId);
                    // The first attempt is sent as it is, only a repeated one gets a new id
                    if (attempts > 0)
                    {
                        request!["id"] = attemptId;
                        text = UseGateway2RequestFormat ? FormatGateway2Request(request!) : request.ToJsonString();
                    }
                }

                if (attempts > 0)
                    MiHomeMetrics.RecordMiioRetry(method);
                attempts++;
                var bytes = initialPacket!.BuildMessage(text, _cipher, CurrentDeviceStamp());
                await _udpClient.SendAsync(bytes, bytes.Length, _endpoint).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();

                var attemptEnd = repeat ? Min(GetUtcNow() + AttemptTimeout, deadline) : deadline;
                while (await ReceiveUntilAsync(attemptEnd, cancellationToken).ConfigureAwait(false) is { } received)
                {
                    if (ReadResponse(received) is not { } response) continue;
                    outcome = "success";
                    return response;
                }
            }

            if (invalidResponse is not null)
                ExceptionDispatchInfo.Capture(invalidResponse).Throw();
            if (!repeat && attempts > 0)
                throw new TimeoutException(CreateTimeoutException(attempts).Message +
                    " The command was sent once; its outcome is unknown. Check device state before sending it again.");
            throw CreateTimeoutException(attempts);
        }
        catch (TimeoutException)
        {
            outcome = "timeout";
            throw;
        }
        finally
        {
            MiHomeMetrics.RecordMiioRequestDuration(stopwatch.Elapsed.TotalMilliseconds, method, outcome);
        }
    }

    // A reply to an earlier attempt can arrive while waiting for the new hello.
    private async Task<string?> RefreshHelloAsync(DateTime deadline, Func<byte[], string?> readResponse,
        CancellationToken cancellationToken)
    {
        var bytes = HELLO_REQUEST.ToByteArray();
        await _udpClient.SendAsync(bytes, bytes.Length, _endpoint).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var refreshEnd = Min(GetUtcNow() + Min(HelloRefreshTimeout, AttemptTimeout), deadline);
        while (await ReceiveUntilAsync(refreshEnd, cancellationToken).ConfigureAwait(false) is { } received)
        {
            if (received.Length != HELLO_LENGTH)
            {
                if (readResponse(received) is { } response) return response;
                continue;
            }

            try { RememberHello(new MiioPacket(received)); }
            catch (InvalidDataException) { continue; }
            return null;
        }
        return null;
    }

    private void RememberDeviceStamp(uint stamp)
    {
        _deviceStamp = stamp;
        _sinceDeviceStamp.Restart();
    }

    private uint CurrentDeviceStamp() => unchecked(_deviceStamp + (uint)_sinceDeviceStamp.Elapsed.TotalSeconds);

    // A missing id is distinct from an invalid id or malformed response. Only callers sending
    // an unnumbered raw request may accept a valid object with no id.
    private static bool TryReadResponseId(string response, out int? id)
    {
        id = null;
        try
        {
            using var document = JsonDocument.Parse(response);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return false;
            var hasId = false;
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.Name != "id") continue;
                if (hasId || property.Value.ValueKind != JsonValueKind.Number || !property.Value.TryGetInt32(out var value))
                    return false;
                hasId = true;
                id = value;
            }
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;

    /// <summary>
    /// Returns the next datagram, or null if none arrives until the given time
    /// </summary>
    private async Task<byte[]?> ReceiveUntilAsync(DateTime until, CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var remaining = until - GetUtcNow();
            if (remaining <= TimeSpan.Zero) return null;

            // UdpClient.ReceiveAsync ignores Socket.ReceiveTimeout and netstandard2.0 has no cancellable overload,
            // so the receive is raced against a delay and, when the delay wins, kept for the next wait
            var receive = _pendingReceive ??= _udpClient.ReceiveAsync();

            using (var delayCancellation = new CancellationTokenSource())
            {
                using var linkedDelayCancellation = CancellationTokenSource.CreateLinkedTokenSource(delayCancellation.Token, cancellationToken);
                var timeout = WaitForReceiveTimeoutAsync(remaining, linkedDelayCancellation.Token);
                var completed = await Task.WhenAny(receive, timeout).ConfigureAwait(false);
                delayCancellation.Cancel();
                cancellationToken.ThrowIfCancellationRequested();
                if (completed != receive) return null;
            }

            _pendingReceive = null;
            try
            {
                var datagram = await receive.ConfigureAwait(false);
                if (datagram.RemoteEndPoint.Equals(_endpoint)) return datagram.Buffer;
            }
            catch (SocketException)
            {
                // e.g. an ICMP "port unreachable" for an earlier datagram, it is the same as no answer
                continue;
            }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _lifetime.Cancel();
        _lifetime.Dispose();
        // Closing the socket faults a pending receive, its exception is observed here
        _pendingReceive?.ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted);
        _udpClient?.Close();
    }

    private async Task SendHelloPacketIfNeededAsync(DateTime deadline, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (initialPacket != null) return;

        var bytes = HELLO_REQUEST.ToByteArray();
        var attempts = 0;

        while (GetUtcNow() < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();
            attempts++;
            await _udpClient.SendAsync(bytes, bytes.Length, _endpoint).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            var attemptEnd = Min(GetUtcNow() + AttemptTimeout, deadline);
            while (await ReceiveUntilAsync(attemptEnd, cancellationToken).ConfigureAwait(false) is { } received)
            {
                // hello response message must be 32 bytes, anything else is a late answer to an earlier request
                if (received.Length != HELLO_LENGTH) continue;

                try { RememberHello(new MiioPacket(received)); }
                catch (InvalidDataException) { continue; }
                return;
            }
        }

        throw CreateTimeoutException(attempts);
    }
}
