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

    [Theory]
    [InlineData("life")]
    [InlineData("mac")]
    [InlineData("fw_ver")]
    [InlineData("hw_ver")]
    [InlineData("miio_ver")]
    [InlineData("ap")]
    [InlineData("netif")]
    [InlineData("ap.ssid")]
    [InlineData("ap.bssid")]
    [InlineData("ap.rssi")]
    [InlineData("netif.localIp")]
    [InlineData("netif.mask")]
    [InlineData("netif.gw")]
    public async Task Missing_Info_Field_Gets_A_Default_Value(string path)
    {
        var response = JsonNode.Parse(await _miioTransport.Object.SendMessageAsync("{\"method\":\"miIO.info\"}"));
        response["result"]["model"] = "test.model";
        var parts = path.Split('.');
        var parent = parts.Length == 1 ? response["result"] : response["result"][parts[0]];
        parent.AsObject().Remove(parts[^1]);
        _miioTransport.Setup(t => t.SendMessageAsync(It.IsAny<string>())).ReturnsAsync(response.ToJsonString());
        using var device = new InfoProbe(_miioTransport.Object);

        var info = await device.GetInfoAsync();

        var expected = new MiioDeviceInfo("test.model", "1.0.5_0008", "Linux", "0.0.9", "34:EF:44:49:BC:63", 502175,
            new MiioWifiInfo("ssid1", "bssid1", -35, 2437),
            new MiioNetworkInfo("192.168.1.100", "255.255.255.0", "192.168.1.1"));
        expected = path switch
        {
            "life" => expected with { UptimeSeconds = 0 },
            "mac" => expected with { Mac = string.Empty },
            "fw_ver" => expected with { FirmwareVersion = string.Empty },
            "hw_ver" => expected with { Hardware = string.Empty },
            "miio_ver" => expected with { MiioVersion = string.Empty },
            "ap" => expected with { Wifi = new MiioWifiInfo(string.Empty, string.Empty, 0, 0) },
            "netif" => expected with { Network = new MiioNetworkInfo(string.Empty, string.Empty, string.Empty) },
            "ap.ssid" => expected with { Wifi = expected.Wifi with { Ssid = string.Empty } },
            "ap.bssid" => expected with { Wifi = expected.Wifi with { Bssid = string.Empty } },
            "ap.rssi" => expected with { Wifi = expected.Wifi with { Rssi = 0 } },
            "netif.localIp" => expected with { Network = expected.Network with { Ip = string.Empty } },
            "netif.mask" => expected with { Network = expected.Network with { Mask = string.Empty } },
            "netif.gw" => expected with { Network = expected.Network with { Gateway = string.Empty } },
            _ => throw new ArgumentOutOfRangeException(nameof(path)),
        };
        info.Should().Be(expected);
        _miioTransport.Verify(t => t.Dispose(), Times.Never);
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
