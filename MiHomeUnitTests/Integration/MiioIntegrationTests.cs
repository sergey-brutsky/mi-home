using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using MiHomeEmulator;
using MiHomeLib;
using MiHomeLib.MiioDevices;
using MiHomeLib.MiioDevices.Internal;
using Xunit;

namespace MiHomeUnitTests.Integration;

[Collection(IntegrationCollection.Name)]
[Trait("Category", "Integration")]
public sealed class MiioIntegrationTests
{
    private const string Token = "0123456789abcdef0123456789abcdef";

    [Fact(Timeout = 30_000)]
    public async Task Safe_request_retries_but_non_idempotent_request_is_sent_once()
    {
        await using var emulator = new MiioEmulator(Token);
        using var transport = new MiioTransport("127.0.0.1", Token, emulator.Port)
        {
            AttemptTimeout = TimeSpan.FromMilliseconds(50),
            ResponseTimeout = TimeSpan.FromMilliseconds(350),
        };

        emulator.DropNextRequests = 2;
        var response = await transport.RequestAsync("get_prop", new[] { "power" }, MiioRetryPolicy.SafeToRepeat);
        Assert.Contains("\"result\"", response);
        Assert.Equal(3, emulator.ReceivedRequests.Count);

        emulator.DropNextRequests = 1;
        var before = emulator.ReceivedRequests.Count;
        await Assert.ThrowsAsync<TimeoutException>(() =>
            transport.RequestAsync("set_properties", new[] { "power", "on" }, MiioRetryPolicy.DoNotRepeat));
        Assert.Equal(before + 1, emulator.ReceivedRequests.Count);
    }

    [Fact(Timeout = 30_000)]
    public async Task GetInfoAsync_Uses_Safe_Retry_And_Parses_Emulator_Response()
    {
        await using var emulator = new MiioEmulator(Token);
        using var transport = new MiioTransport("127.0.0.1", Token, emulator.Port)
        {
            AttemptTimeout = TimeSpan.FromMilliseconds(50),
            ResponseTimeout = TimeSpan.FromMilliseconds(350),
        };
        using var device = new Probe(transport);
        emulator.DropNextRequests = 1;

        var info = await device.GetInfoAsync();

        Assert.Equal("miio.emulator", info.Model);
        Assert.Equal("127.0.0.1", info.Network.Ip);
        Assert.Equal(0, info.Wifi.Frequency);
        Assert.Equal(2, emulator.ReceivedRequests.Count);
        Assert.All(emulator.ReceivedRequests, request => Assert.Equal("miIO.info", request["method"]?.GetValue<string>()));
    }

    [Fact(Timeout = 30_000)]
    public async Task TurnOnAsync_Is_Canceled_While_The_Device_Does_Not_Answer()
    {
        await using var emulator = new MiioEmulator(Token) { DropNextRequests = 1000 };
        using var transport = new MiioTransport("127.0.0.1", Token, emulator.Port)
        {
            ResponseTimeout = TimeSpan.FromSeconds(30),
        };
        using var device = new XiaomiSmartPlug2Euro(transport);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        var elapsed = Stopwatch.StartNew();

        Func<Task> turnOn = () => device.TurnOnAsync(cancellation.Token);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(turnOn);
        Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(5), $"cancellation took {elapsed.Elapsed}");
    }

    private sealed class Probe(IMiioTransport transport) : MiioDevice(transport) { }
}
