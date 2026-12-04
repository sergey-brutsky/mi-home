using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using MiHomeEmulator;
using MiHomeLib.Devices;
using MiHomeLib.MiioDevices.Internal;
using MiHomeLib.MqttGateway;
using MiHomeLib.MqttGateway.Discovery;
using MiHomeUnitTests.Integration;
using Xunit;

namespace MiHomeUnitTests.Transports.Mqtt;

[Collection(IntegrationCollection.Name)]
[Trait("Category", "Integration")]
public sealed class MqttAsyncSendTests
{
    private const string MiioToken = "0123456789abcdef0123456789abcdef";
    private const string Did = "lumi.158d000000001234";

    [Fact(Timeout = 30_000)]
    public async Task First_publish_opens_the_connection_and_reaches_the_broker()
    {
        await using var broker = new MqttBrokerEmulator();
        using var transport = CreateTransport(broker);

        await transport.PublishAsync("zigbee/recv", "hello", CancellationToken.None);

        var received = await broker.Received.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("zigbee/recv", received.Topic);
        Assert.Equal("hello", received.Payload);
        Assert.Equal(1, broker.ConnectedClientCount);
    }

    [Fact(Timeout = 30_000)]
    public async Task Parallel_publishes_arrive_as_whole_packets()
    {
        await using var broker = new MqttBrokerEmulator();
        using var transport = CreateTransport(broker);
        var payloads = Enumerable.Range(0, 20)
            .Select(index => $"payload-{index:00}-" + new string((char)('a' + index), index * 37))
            .ToArray();

        await Task.WhenAll(payloads.Select(payload =>
            transport.PublishAsync("zigbee/recv", payload, CancellationToken.None)));

        var received = new List<string>();
        for (var index = 0; index < payloads.Length; index++)
            received.Add((await broker.Received.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5))).Payload);

        Assert.Equal(payloads.OrderBy(payload => payload), received.OrderBy(payload => payload));
    }

    [Fact(Timeout = 30_000)]
    public async Task Publish_with_a_canceled_token_sends_nothing()
    {
        await using var broker = new MqttBrokerEmulator();
        using var transport = CreateTransport(broker);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => transport.PublishAsync("zigbee/recv", "blocked", canceled.Token));

        Assert.False(broker.Received.TryRead(out _));
        Assert.Equal(0, broker.ConnectedClientCount);
    }

    [Fact(Timeout = 30_000)]
    public async Task Publish_during_reconnect_reports_the_lost_connection_and_keeps_one_socket()
    {
        await using var broker = new MqttBrokerEmulator();
        using var transport = CreateTransport(broker);
        // Long enough that the reconnect loop cannot restore the connection while the test publishes.
        transport.ReconnectDelays = [TimeSpan.FromSeconds(5)];

        await transport.PublishAsync("zigbee/recv", "first", CancellationToken.None);
        await broker.Received.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));

        var lost = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.ConnectionLost += () => lost.TrySetResult();
        await broker.DropConnectionsAsync();
        await lost.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => transport.PublishAsync("zigbee/recv", "second", CancellationToken.None));

        Assert.Contains("lost, reconnecting", exception.Message);
        Assert.Equal(0, broker.ConnectedClientCount);
    }

    [Fact(Timeout = 30_000)]
    public async Task Device_write_is_delivered_through_the_async_transport()
    {
        await using var miio = CreateMiioEmulator();
        await using var broker = new MqttBrokerEmulator();
        using var mqtt = CreateTransport(broker);
        await using var gateway = new MultimodeGateway(Did, new MiioTransport("127.0.0.1", MiioToken, miio.Port), mqtt,
            new FixedDevicesDiscoverer([new ZigBeeDeviceInfo(Did, AqaraT1WithNeutral.LUMI_MQTT_MODEL)]),
            NullLoggerFactory.Instance);

        await gateway.DiscoverDevicesAsync();
        var device = gateway.GetDeviceById<AqaraT1WithNeutral>(Did);
        Assert.NotNull(device);

        await device!.PowerOnAsync();

        var write = await broker.Received.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("zigbee/recv", write.Topic);
        var command = JsonNode.Parse(write.Payload)!.AsObject();
        Assert.Equal("write", command["cmd"]!.GetValue<string>());
        Assert.Equal(Did, command["did"]!.GetValue<string>());
        Assert.NotNull(command["mi_spec"]);
    }

    private static MqttTransport CreateTransport(MqttBrokerEmulator broker) =>
        new("127.0.0.1", broker.Port, ["zigbee/send"], "zigbee/recv", NullLoggerFactory.Instance,
            operationTimeout: TimeSpan.FromSeconds(2), pingInterval: TimeSpan.FromSeconds(5),
            pingResponseTimeout: TimeSpan.FromSeconds(2));

    private static MiioEmulator CreateMiioEmulator()
    {
        var emulator = new MiioEmulator(MiioToken)
        {
            Handler = request =>
            {
                if (request["method"]?.GetValue<string>() != "get_device_prop")
                    return new JsonObject
                    {
                        ["life"] = 1,
                        ["miio_ver"] = "0.0.0",
                        ["fw_ver"] = "1.0.0",
                        ["mac"] = "00:00:00:00:00:00",
                        ["hw_ver"] = "emulator",
                        ["ap"] = new JsonObject { ["ssid"] = "loopback", ["bssid"] = "00:00:00:00:00:00", ["rssi"] = 0, ["freq"] = 0 },
                        ["netif"] = new JsonObject { ["localIp"] = "127.0.0.1", ["mask"] = "255.0.0.0", ["gw"] = "127.0.0.1" },
                        ["model"] = "miio.emulator",
                    };
                var parameters = request["params"] as JsonArray ?? [];
                var values = new JsonArray();
                for (var index = 1; index < parameters.Count; index++) values.Add(0);
                return new JsonObject { ["code"] = 0, ["result"] = values };
            },
        };
        return emulator;
    }
}
