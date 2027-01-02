using Microsoft.Extensions.Logging;
using MiHomeLib.Helpers;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System;
using System.Threading;
using System.Text.Json.Nodes;

namespace MiHomeLib.XiaomiGateway2;

internal sealed class UdpTransport : IGateway2Transport
{
    private readonly UdpClient _udpClient;
    private readonly IPEndPoint _destination;
    private readonly IPAddress _localAddress;
    private readonly Microsoft.Extensions.Logging.ILogger _logger;
    private readonly Task _receiveTask;
    private readonly CancellationTokenSource _stop = new();
    private int _disposed;
    public string? Token { get; set; }
    internal Task Completion => _receiveTask;
    internal TimeSpan MaxReceiveErrorDelay { get; set; } = TimeSpan.FromSeconds(30);
    internal TimeSpan ReceiveErrorDelay { get; set; } = TimeSpan.FromSeconds(1);
    internal Func<Task<UdpReceiveResult>> Receive { get; set; }

    public UdpTransport(string multicastAddress = "224.0.0.50", int serverPort = 9898,
        Microsoft.Extensions.Logging.ILoggerFactory? loggerFactory = null, IPAddress? localAddress = null)
        : this(CreateSocket(multicastAddress, serverPort, localAddress ?? IPAddress.Any),
            new IPEndPoint(IPAddress.Parse(multicastAddress), serverPort), loggerFactory, localAddress) { }

    internal UdpTransport(UdpClient socket, IPEndPoint destination, Microsoft.Extensions.Logging.ILoggerFactory? loggerFactory,
        IPAddress? localAddress = null)
    {
        _localAddress = localAddress ?? IPAddress.Any;
        _udpClient = socket;
        _destination = destination;
        _logger = (loggerFactory ?? Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance).CreateLogger(nameof(UdpTransport));
        Receive = () => _udpClient.ReceiveAsync();
        _receiveTask = ReceiveAsync();
    }

    private static UdpClient CreateSocket(string address, int port, IPAddress localAddress)
    {
        var socket = new UdpClient();
        try
        {
            socket.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            socket.Client.Bind(new IPEndPoint(IPAddress.Any, port));
            // IPAddress.Any leaves the choice of the interface to the system.
            if (!localAddress.Equals(IPAddress.Any))
                socket.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, localAddress.GetAddressBytes());
            socket.JoinMulticastGroup(IPAddress.Parse(address), localAddress);
            return socket;
        }
        catch { socket.Dispose(); throw; }
    }

    private async Task ReceiveAsync()
    {
        try
        {
            long consecutiveErrors = 0;
            var delay = TimeSpan.Zero;
            while (Volatile.Read(ref _disposed) == 0)
            {
                UdpReceiveResult packet;
                try
                {
                    packet = await Receive().ConfigureAwait(false);
                    if (consecutiveErrors != 0)
                        _logger.LogInformation("Gateway 2 UDP receiving is restored after {Count} errors", consecutiveErrors);
                    consecutiveErrors = 0;
                }
                catch (SocketException exception)
                {
                    if (Volatile.Read(ref _disposed) != 0) break;
                    MiHomeMetrics.RecordMessageDropped("XiaomiGateway2", "receive_error");
                    if (++consecutiveErrors == 1 || consecutiveErrors % 10 == 0)
                        _logger.LogWarning(exception, "Gateway 2 UDP receive failed, receiving continues");
                    delay = consecutiveErrors == 1 ? ReceiveErrorDelay :
                        TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, MaxReceiveErrorDelay.Ticks));
                    await Task.Delay(delay, _stop.Token).ConfigureAwait(false);
                    continue;
                }
                var message = Encoding.UTF8.GetString(packet.Buffer);
                var handlers = OnMessageReceived;
                if (handlers is null) continue;
                foreach (Action<string, IPAddress?> handler in handlers.GetInvocationList())
                {
                    try { handler(message, packet.RemoteEndPoint.Address); }
                    catch (Exception exception) { _logger.LogError(exception, "Gateway 2 UDP subscriber failed."); }
                }
            }
        }
        catch (Exception) when (Volatile.Read(ref _disposed) != 0) { }
        catch (Exception exception)
        {
            MiHomeMetrics.RecordMessageDropped("XiaomiGateway2", "receive_error");
            _logger.LogError(exception, "Gateway 2 UDP receive loop stopped.");
        }
    }

    public void SendDiscover() => Send(DiscoverMessage());

    public void SendRead(string sid) => Send(ReadMessage(sid));

    public void SendWrite(string sid, string model, string gatewayPassword, params (string Key, string Value)[] data) =>
        Send(WriteMessage(sid, model, Gateway2KeyBuilder.BuildKey(Token!, gatewayPassword).ToHex(), data));

    internal static JsonObject DiscoverMessage() => new() { ["cmd"] = "get_id_list" };

    internal static JsonObject ReadMessage(string sid) => new() { ["cmd"] = "read", ["sid"] = sid };

    internal static JsonObject WriteMessage(string sid, string model, string key, params (string Key, string Value)[] data)
    {
        var values = new JsonObject();
        foreach (var (name, value) in data) values[name] = value;
        values["key"] = key;

        return new JsonObject { ["cmd"] = "write", ["model"] = model, ["sid"] = sid, ["data"] = values };
    }

    private void Send(JsonObject message)
    {
        var buffer = Encoding.UTF8.GetBytes(message.ToJsonString());
        _udpClient.Send(buffer, buffer.Length, _destination);
    }

    public void RejoinGroup()
    {
        // Joining a group twice on the same socket is an error.
        var membership = new MulticastOption(_destination.Address, _localAddress);
        try { _udpClient.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.DropMembership, membership); }
        catch (SocketException) { } // The system may have already dropped the membership.
        _udpClient.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.AddMembership, membership);
    }

    public event Action<string, IPAddress?> OnMessageReceived = (_, _) => { };

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _stop.Cancel();
        _udpClient.Dispose();
        _ = _receiveTask.ContinueWith(_ => _stop.Dispose(), TaskScheduler.Default);
    }
}
