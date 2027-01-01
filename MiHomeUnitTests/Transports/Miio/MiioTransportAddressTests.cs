using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using MiHomeLib.Helpers;
using MiHomeLib.MiioDevices.Internal;
using Xunit;
using static MiHomeLib.MiioDevices.Internal.MiioTransport;

namespace MiHomeUnitTests.Transports.Miio;

[Trait("Category", "Integration")]
public sealed class MiioTransportAddressTests
{
    private const string Token = "0123456789abcdef0123456789abcdef";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Commands_Follow_The_Device_To_Its_New_Address(bool afterTimeout)
    {
        await using var oldAddress = new Device(12);
        await using var newAddress = new Device(12);
        using var transport = OpenTransport(oldAddress);
        await Send(transport, 1);
        oldAddress.Silent = true;
        if (afterTimeout) await Assert.ThrowsAsync<TimeoutException>(() => Send(transport, 2));

        transport.OfferEndpoint(newAddress.Endpoint);
        await Send(transport, 3);
        await Send(transport, 4);

        Assert.Equal(new[] { 3, 4 }, newAddress.Requests.ToArray());
        Assert.Equal(1, newAddress.Hellos);
    }

    [Fact]
    public async Task Another_Device_At_The_Offered_Address_Gets_No_Commands()
    {
        await using var oldAddress = new Device(12);
        await using var otherDevice = new Device(13);
        using var transport = OpenTransport(oldAddress);
        await Send(transport, 1);

        transport.OfferEndpoint(otherDevice.Endpoint);
        await Send(transport, 2);
        Assert.Equal(2, otherDevice.Hellos);
        transport.OfferEndpoint(otherDevice.Endpoint);
        await Send(transport, 3);

        Assert.Equal(2, otherDevice.Hellos);
        Assert.Empty(otherDevice.Requests);
        Assert.Equal(new[] { 1, 2, 3 }, oldAddress.Requests.ToArray());
    }

    [Fact]
    public async Task Rejected_Address_Is_Checked_Again_After_A_Timeout()
    {
        await using var oldAddress = new Device(12);
        await using var newAddress = new Device(12) { Silent = true };
        using var transport = OpenTransport(oldAddress);
        await Send(transport, 1);
        transport.OfferEndpoint(newAddress.Endpoint);
        await Send(transport, 2);
        Assert.Equal(2, newAddress.Hellos);

        oldAddress.Silent = true;
        newAddress.Silent = false;
        transport.OfferEndpoint(newAddress.Endpoint);
        await Assert.ThrowsAsync<TimeoutException>(() => Send(transport, 3));
        transport.OfferEndpoint(newAddress.Endpoint);
        await Send(transport, 4);

        Assert.Equal(3, newAddress.Hellos);
        Assert.Equal(new[] { 4 }, newAddress.Requests.ToArray());
    }

    private static MiioTransport OpenTransport(Device device) => new("127.0.0.1", Token, device.Endpoint.Port)
    {
        ResponseTimeout = TimeSpan.FromMilliseconds(500),
        HelloRefreshTimeout = TimeSpan.FromMilliseconds(100)
    };

    private static Task<string> Send(MiioTransport transport, int id) =>
        transport.SendMessageAsync($$"""{"id":{{id}},"method":"action","params":[]}""");

    private sealed class Device : IAsyncDisposable
    {
        private readonly UdpClient _socket = new(new IPEndPoint(IPAddress.Loopback, 0));
        private readonly CancellationTokenSource _stop = new();
        private readonly byte[] _hello = "213100200000000000000000002e587300000000000000000000000000000000".ToByteArray();
        private readonly Task _loop;
        private int _hellos;

        public IPEndPoint Endpoint => (IPEndPoint)_socket.Client.LocalEndPoint;
        public int Hellos => Volatile.Read(ref _hellos);
        public volatile bool Silent;
        public ConcurrentQueue<int> Requests { get; } = new();

        public Device(uint id)
        {
            BinaryPrimitives.WriteUInt32BigEndian(_hello.AsSpan(8, 4), id);
            _loop = ReceiveAsync();
        }

        private async Task ReceiveAsync()
        {
            try
            {
                while (true)
                {
                    var received = await _socket.ReceiveAsync(_stop.Token);
                    if (received.Buffer.Length == _hello.Length)
                    {
                        Interlocked.Increment(ref _hellos);
                        if (!Silent) await _socket.SendAsync(_hello, received.RemoteEndPoint, _stop.Token);
                        continue;
                    }

                    var request = JsonNode.Parse(new MiioPacket(received.Buffer).GetResponseData(Token));
                    var id = request["id"].GetValue<int>();
                    Requests.Enqueue(id);
                    if (Silent) continue;

                    var response = new JsonObject { ["id"] = id, ["result"] = new JsonArray("ok") }.ToJsonString();
                    var bytes = new MiioPacket(_hello).BuildMessage(response, Token).ToByteArray();
                    await _socket.SendAsync(bytes, received.RemoteEndPoint, _stop.Token);
                }
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
        }

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            try { await _loop; }
            finally
            {
                _socket.Dispose();
                _stop.Dispose();
            }
        }
    }
}
