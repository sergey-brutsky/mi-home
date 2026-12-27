using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using MiHomeLib;
using MiHomeLib.MiioDevices;
using MiHomeLib.MqttGateway;
using MiHomeEmulator;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace MiHomeUnitTests.Options;

public sealed class DeferredConnectionTests
{
    private const string UnreachableIp = "192.0.2.1";
    private const string Token = "0123456789abcdef0123456789abcdef";
    private const string Did = "lumi.158d000000001234";

    public static TheoryData<string> Short_constructor_types()
    {
        var data = new TheoryData<string>();
        foreach (var type in Short_constructor_candidates())
            data.Add(type.FullName!);
        return data;
    }

    [Theory]
    [MemberData(nameof(Short_constructor_types))]
    public async Task Short_constructor_makes_no_network_request_and_returns_immediately(string typeName)
    {
        var type = typeof(MiioDevice).Assembly.GetType(typeName, throwOnError: true)!;
        WarmUp(type);

        var elapsed = Stopwatch.StartNew();
        var instance = (IDisposable)ShortConstructor(type).Invoke(Arguments(type));
        elapsed.Stop();
        using (instance)
        {
            // TEST-NET-1 is never routed, so a constructor that connected would need seconds or throw.
            Assert.True(elapsed.Elapsed < TimeSpan.FromMilliseconds(200),
                $"{typeName} spent {elapsed.ElapsedMilliseconds} ms in its constructor");
        }

        await Task.CompletedTask;
    }

    [Fact]
    public void Every_public_gateway_and_device_has_a_short_constructor()
    {
        var expected = new[]
        {
            typeof(MiHomeLib.XiaomiGateway2.XiaomiGateway2), typeof(MultimodeGateway), typeof(MultimodeGateway2China),
            typeof(MultimodeGateway2Global), typeof(AqaraHubE1China), typeof(XiaomiSmartPlug2Euro),
            typeof(MijiaSmartSocket2China), typeof(XiaomiRobotVacuumX20Plus), typeof(XiaomiRobotVacuumMop3C),
            typeof(XiaomiSmartAirPurifier4Lite), typeof(XiaomiAirHumidifierV1), typeof(XiaomiRobotVacuumCleanerV1),
        };

        foreach (var type in expected)
        {
            var constructor = type.GetConstructors().FirstOrDefault(candidate =>
                candidate.GetParameters().All(parameter => parameter.ParameterType == typeof(string)));
            Assert.True(constructor is not null, $"{type.FullName} needs an ip/token constructor");
        }
    }

    [Fact]
    public async Task ConnectAsync_opens_the_connection_to_a_running_broker()
    {
        await using var broker = new MqttBrokerEmulator();
        await using var gateway = new MultimodeGateway(Options(broker.Port));

        await gateway.ConnectAsync();

        Assert.True(broker.ConnectedClientCount > 0);
    }

    [Fact]
    public async Task ConnectAsync_without_a_broker_reports_the_closed_port()
    {
        var port = ClosedPort();
        await using var gateway = new MultimodeGateway(Options(port));

        var exception = await Assert.ThrowsAnyAsync<Exception>(() => gateway.ConnectAsync());

        Assert.Contains(port.ToString(System.Globalization.CultureInfo.InvariantCulture), exception.Message);
    }

    [Fact]
    public async Task ConnectAsync_honors_cancellation()
    {
        await using var gateway = new MultimodeGateway(Options(ClosedPort()));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => gateway.ConnectAsync(new CancellationToken(canceled: true)));
    }

    [Fact(Timeout = 30_000)]
    public async Task ConnectAsync_during_reconnect_does_not_open_a_second_connection()
    {
        await using var broker = new MqttBrokerEmulator();
        await using var gateway = new MultimodeGateway(Options(broker.Port, [TimeSpan.FromMilliseconds(300)]));
        var lost = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var restored = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        gateway.OnConnectionLostAsync += () => { lost.TrySetResult(true); return Task.CompletedTask; };
        gateway.OnConnectionRestoredAsync += () => { restored.TrySetResult(true); return Task.CompletedTask; };
        await gateway.ConnectAsync();

        await broker.DropConnectionsAsync();
        await lost.Task.WaitAsync(TimeSpan.FromSeconds(5));
        // The reconnect loop waits 300 ms; these calls happen while it owns the connection
        await Task.WhenAll(gateway.ConnectAsync(), gateway.ConnectAsync());
        await restored.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Task.Delay(300);

        Assert.Equal(1, broker.ConnectedClientCount);
    }

    [Fact(Timeout = 30_000)]
    public async Task ConnectAsync_stops_waiting_for_a_pending_connection_when_canceled()
    {
        // Accepts the TCP connection but never answers CONNECT, so the attempt hangs until its own timeout
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        await using var gateway = new MultimodeGateway(Options(port));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        var elapsed = Stopwatch.StartNew();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => gateway.ConnectAsync(cancellation.Token));
        elapsed.Stop();

        Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(1), $"ConnectAsync returned after {elapsed.ElapsedMilliseconds} ms");
    }

    private static MqttGatewayOptions Options(int port, IReadOnlyList<TimeSpan> reconnectDelays) => new()
    {
        Ip = "127.0.0.1",
        Token = Token,
        Did = Did,
        MqttPort = port,
        LoggerFactory = NullLoggerFactory.Instance,
        ReconnectDelays = reconnectDelays,
    };

    private static MqttGatewayOptions Options(int port) => new()
    {
        Ip = "127.0.0.1",
        Token = Token,
        Did = Did,
        MqttPort = port,
        LoggerFactory = NullLoggerFactory.Instance,
    };

    private static int ClosedPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static IEnumerable<Type> Short_constructor_candidates() =>
        typeof(MiioDevice).Assembly.GetExportedTypes()
            .Where(type => type.IsClass && !type.IsAbstract && typeof(IDisposable).IsAssignableFrom(type))
            .Where(type => type.GetConstructors().Any(constructor =>
                constructor.GetParameters().All(parameter => parameter.ParameterType == typeof(string))))
            .OrderBy(type => type.FullName, StringComparer.Ordinal);

    private static void WarmUp(Type type)
    {
        using var instance = (IDisposable)ShortConstructor(type).Invoke(Arguments(type));
    }

    private static object[] Arguments(Type type) => ShortConstructor(type).GetParameters().Length == 3
        ? [UnreachableIp, Token, Did]
        : [UnreachableIp, Token];

    private static ConstructorInfo ShortConstructor(Type type) => type.GetConstructors().First(constructor =>
        constructor.GetParameters().All(parameter => parameter.ParameterType == typeof(string)));

    [Fact]
    public async Task ConnectAsync_after_Dispose_throws_ObjectDisposedException()
    {
        var gateway = new MultimodeGateway(Did, Moq.Mock.Of<IMiioTransport>(), Moq.Mock.Of<IMqttTransport>(),
            Moq.Mock.Of<MiHomeLib.MqttGateway.Discovery.IDevicesDiscoverer>());
        gateway.Dispose();

        var error = await Assert.ThrowsAsync<ObjectDisposedException>(() => gateway.ConnectAsync());
        Assert.Equal(nameof(MultimodeGateway), error.ObjectName);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConnectAsync_ended_by_Dispose_is_ObjectDisposedException_and_by_caller_is_cancellation(bool callerCancels)
    {
        // Accepts the TCP connection but never answers CONNECT, so the attempt waits for CONNACK.
        var silentBroker = new TcpListener(IPAddress.Loopback, 0);
        silentBroker.Start();
        var port = ((IPEndPoint)silentBroker.LocalEndpoint).Port;
        var transport = new MqttTransport("127.0.0.1", port, ["test"], "send",
            NullLoggerFactory.Instance, TimeSpan.FromSeconds(10), reconnectDelays: [TimeSpan.FromMilliseconds(50)]);
        var gateway = new MultimodeGateway(Did, Moq.Mock.Of<IMiioTransport>(), transport,
            Moq.Mock.Of<MiHomeLib.MqttGateway.Discovery.IDevicesDiscoverer>());
        using var cancellation = new CancellationTokenSource();
        try
        {
            var attempt = gateway.ConnectAsync(cancellation.Token);
            await Task.Delay(100);
            if (callerCancels) cancellation.Cancel();
            else gateway.Dispose();

            var error = await Record.ExceptionAsync(() => attempt.WaitAsync(TimeSpan.FromSeconds(3)));
            if (callerCancels) Assert.IsAssignableFrom<OperationCanceledException>(error);
            else Assert.IsType<ObjectDisposedException>(error);
        }
        finally
        {
            await gateway.DisposeAsync();
            silentBroker.Stop();
        }
    }

    [Fact]
    public async Task ConnectAsync_times_out_without_stopping_reconnect()
    {
        await using var broker = new MqttBrokerEmulator();
        var timeout = TimeSpan.FromMilliseconds(400);
        var transport = new MqttTransport("127.0.0.1", broker.Port, ["test"], "send",
            NullLoggerFactory.Instance, timeout, reconnectDelays: [TimeSpan.FromMilliseconds(100)]);
        await using var gateway = new MultimodeGateway(Did, Moq.Mock.Of<IMiioTransport>(), transport,
            Moq.Mock.Of<MiHomeLib.MqttGateway.Discovery.IDevicesDiscoverer>());
        var lost = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var restored = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        gateway.OnConnectionLostAsync += () => { lost.TrySetResult(true); return Task.CompletedTask; };
        gateway.OnConnectionRestoredAsync += () => { restored.TrySetResult(true); return Task.CompletedTask; };
        await gateway.ConnectAsync();
        broker.RefuseConnections = true;
        await broker.DropConnectionsAsync();
        await lost.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var attempt = gateway.ConnectAsync();
        var error = await Assert.ThrowsAsync<TimeoutException>(() => attempt.WaitAsync(timeout + TimeSpan.FromSeconds(1)));
        Assert.Contains("reconnecting continues in the background", error.Message);
        broker.RefuseConnections = false;
        await restored.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await gateway.ConnectAsync();
    }

}
