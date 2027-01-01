using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using MiHomeEmulator;
using MiHomeSetup;
using MiHomeUnitTests.Infrastructure.Fakes;
using Xunit;

namespace MiHomeUnitTests.Setup;

public sealed class SetupApplicationTests
{
    private static readonly GatewayProfile Profile = GatewayProfile.Resolve("lumi.gateway.aqcn02") with { Prompt = "# " };

    [Fact]
    public async Task Closed_Mqtt_Port_Is_Reported_As_Not_Ready()
    {
        await using var telnet = CreateTelnetServer();
        using var output = new StringWriter();
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        var mqttPort = ((IPEndPoint)socket.LocalEndPoint).Port;

        var readiness = await SetupApplication.CheckAsync("127.0.0.1", Profile, output,
            CancellationToken.None, mqttPort, telnet.Port);

        Assert.False(readiness.Mqtt);
        Assert.True(readiness.Discovery);
        Assert.Contains("FAIL MQTT", output.ToString());
        Assert.DoesNotContain("PASS MQTT", output.ToString());
    }

    [Fact]
    public async Task Working_Broker_And_Discovery_Are_Reported_As_Ready()
    {
        await using var telnet = CreateTelnetServer();
        await using var broker = new MqttBrokerEmulator();
        using var output = new StringWriter();

        var readiness = await SetupApplication.CheckAsync("127.0.0.1", Profile, output,
            CancellationToken.None, broker.Port, telnet.Port);

        Assert.True(readiness.Ready);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0, "--help")]
    [InlineData(2, "unknown")]
    [InlineData(2, "check", "--host", "not-an-ip")]
    public async Task Arguments_Select_The_Exit_Code(int expected, params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        Assert.Equal(expected, await SetupApplication.RunAsync(args, output, error, CancellationToken.None));
        Assert.NotEmpty(expected == 0 ? output.ToString() : error.ToString());
        Assert.Empty(expected == 0 ? error.ToString() : output.ToString());
    }

    [Fact]
    public async Task Cancellation_Returns_130()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        Assert.Equal(130, await SetupApplication.RunAsync(
            ["check", "--host", "127.0.0.1", "--model", "lumi.gateway.aqcn02"], output, error, new CancellationToken(true)));
        Assert.Contains("Operation cancelled", error.ToString());
    }

    private static FakeTelnetServer CreateTelnetServer() =>
        new(new() { ["/data/zigbee/device.info"] = """{"devInfo":[]}"""u8.ToArray() });
}
