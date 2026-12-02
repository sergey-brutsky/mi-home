using System;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using FluentAssertions;
using MiHomeLib.MiioDevices;
using MiHomeUnitTests.Infrastructure;
using Moq;
using Xunit;

namespace MiHomeUnitTests.Devices.Miio;

public sealed class MiioDeviceInfoTests : MiioDeviceTestBase
{
    public MiioDeviceInfoTests() => SetupMiioInfo();

    [Fact]
    public async Task Reads_Complete_Info_And_Requests_It_Again_On_Each_Call()
    {
        var response = JsonNode.Parse(await _miioTransport.Object.SendMessageAsync("{\"method\":\"miIO.info\"}"));
        response["result"]["model"] = "test.model";
        _miioTransport.Setup(t => t.SendMessageAsync(It.IsAny<string>())).ReturnsAsync(response.ToJsonString());
        _miioTransport.Invocations.Clear();
        using var device = new InfoProbe(_miioTransport.Object);

        var info = await device.GetInfoAsync();

        info.Should().Be(new MiioDeviceInfo("test.model", "1.0.5_0008", "Linux", "0.0.9", "34:EF:44:49:BC:63", 502175,
            new MiioWifiInfo("ssid1", "bssid1", -35, 2437),
            new MiioNetworkInfo("192.168.1.100", "255.255.255.0", "192.168.1.1")));
        (await device.GetInfoAsync()).Should().Be(info);
        _miioTransport.Verify(t => t.SendMessageAsync(It.IsAny<string>()), Times.Exactly(2));
    }

    [Fact]
    public async Task Info_Request_Uses_The_Same_Parsing_Error_For_Every_Miot_Device()
    {
        _miioTransport.Setup(t => t.SendMessageAsync(It.IsAny<string>())).ReturnsAsync((string)null);
        using var device = new InfoProbe(_miioTransport.Object);
        // 4.0 defers the miIO.info request: the constructor no longer performs it.
        using var purifier = new XiaomiSmartAirPurifier4Lite(_miioTransport.Object);
        _miioTransport.Verify(t => t.SendMessageAsync(It.IsAny<string>()), Times.Never);

        var requestError = await FluentActions.Awaiting(() => device.GetInfoAsync())
            .Should().ThrowExactlyAsync<InvalidOperationException>();
        var deviceError = await FluentActions.Awaiting(() => purifier.GetInfoAsync())
            .Should().ThrowExactlyAsync<InvalidOperationException>();

        deviceError.Which.Message.Should().Be(requestError.Which.Message);
    }

    [Fact]
    public async Task Missing_Optional_Wifi_Frequency_Still_Defaults_To_Zero()
    {
        var response = JsonNode.Parse(await _miioTransport.Object.SendMessageAsync("{\"method\":\"miIO.info\"}"));
        response["result"]["ap"].AsObject().Remove("freq");
        _miioTransport.Setup(t => t.SendMessageAsync(It.IsAny<string>())).ReturnsAsync(response.ToJsonString());
        using var device = new XiaomiSmartAirPurifier4Lite(_miioTransport.Object);
        var info = await device.GetInfoAsync();
        info.Wifi.Frequency.Should().Be(0);
    }

    [Fact]
    public async Task Info_Request_Parses_Optional_Model_As_Null()
    {
        var response = JsonNode.Parse(await _miioTransport.Object.SendMessageAsync("{\"method\":\"miIO.info\"}"));
        response["result"].AsObject().Remove("model");
        _miioTransport.Setup(t => t.SendMessageAsync(It.IsAny<string>())).ReturnsAsync(response.ToJsonString());
        using var device = new XiaomiAirHumidifierV1(_miioTransport.Object);

        var info = await device.GetInfoAsync();

        info.Model.Should().BeNull();
    }

    [Fact]
    public async Task Info_Request_Observes_Cancellation_Before_Sending()
    {
        using var cancellation = new System.Threading.CancellationTokenSource();
        cancellation.Cancel();
        using var device = new InfoProbe(_miioTransport.Object);

        await FluentActions.Awaiting(() => device.GetInfoAsync(cancellation.Token))
            .Should().ThrowAsync<OperationCanceledException>();

        _miioTransport.Verify(t => t.SendMessageAsync(It.IsAny<string>()), Times.Never);
    }

    private sealed class InfoProbe(IMiioTransport transport) : MiioDevice(transport) { }
}
