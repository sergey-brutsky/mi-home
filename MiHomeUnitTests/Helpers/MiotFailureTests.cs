using MiHomeUnitTests.Infrastructure;
using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using MiHomeLib.MiioDevices;
using Xunit;
using Moq;

namespace MiHomeUnitTests.Helpers;

public class MiotFailureTests : MiioDeviceTestBase
{
    public MiotFailureTests() => SetupMiioInfo();

    [Theory]
    [InlineData(typeof(MijiaSmartSocket2China), MijiaSmartSocket2China.MARKET_MODEL, MijiaSmartSocket2China.MODEL)]
    [InlineData(typeof(XiaomiSmartPlug2Euro), XiaomiSmartPlug2Euro.MARKET_MODEL, XiaomiSmartPlug2Euro.MODEL)]
    [InlineData(typeof(XiaomiSmartAirPurifier4Lite), XiaomiSmartAirPurifier4Lite.MARKET_MODEL, XiaomiSmartAirPurifier4Lite.MODEL)]
    [InlineData(typeof(XiaomiRobotVacuumMop3C), XiaomiRobotVacuumMop3C.MARKET_MODEL, XiaomiRobotVacuumMop3C.MODEL)]
    [InlineData(typeof(XiaomiRobotVacuumX20Plus), XiaomiRobotVacuumX20Plus.MARKET_MODEL, XiaomiRobotVacuumX20Plus.MODEL)]
    public async Task Device_Descriptions_Use_Common_Fields_From_Initialization(Type deviceType, string marketModel, string model)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var constructor = deviceType.GetConstructor(flags, null, [typeof(IMiioTransport)], null);
        using var device = (MiotGenericDevice)constructor.Invoke([_miioTransport.Object]);
        // 4.0 defers the miIO.info request: the constructor no longer performs it.
        await device.GetInfoAsync();

        device.ToString().Should().Be($"Model: {marketModel} {model}," +
            " Uptime: 502175 seconds, Miio Version: 0.0.9, Mac: 34:EF:44:49:BC:63," +
            " Firmware Version: 1.0.5_0008, Hardware: Linux, SSID: ssid1, BSSID: bssid1," +
            " RSSI: -35, Freq: 2437, Ip: 192.168.1.100, Mask: 255.255.255.0, Gateway: 192.168.1.1");
        _miioTransport.Verify(transport => transport.SendMessageAsync(It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public void Failed_Info_Is_Reported_By_GetInfoAsync_And_Transport_Is_Disposed_With_The_Device()
    {
        _miioTransport.Setup(x => x.SendMessageAsync(It.IsAny<string>())).Throws(new TimeoutException());
        var device = new Probe(_miioTransport.Object);
        _miioTransport.Verify(x => x.SendMessageAsync(It.IsAny<string>()), Times.Never);

        Action read = () => device.GetInfoAsync().GetAwaiter().GetResult();

        read.Should().Throw<TimeoutException>();
        _miioTransport.Verify(x => x.Dispose(), Times.Never);
        device.Dispose();
        _miioTransport.Verify(x => x.Dispose(), Times.Once);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Info_Accepts_Objects_And_Encoded_Objects(bool encoded)
    {
        var info = System.Text.Json.Nodes.JsonNode.Parse(await _miioTransport.Object.SendMessageAsync("{\"method\":\"miIO.info\"}"));
        if (encoded)
        {
            info["result"]["ap"] = info["result"]["ap"].ToJsonString();
            info["result"]["netif"] = info["result"]["netif"].ToJsonString();
        }
        _miioTransport.Setup(x => x.SendMessageAsync(It.Is<string>(s => s.Contains("miIO.info")))).ReturnsAsync(info.ToJsonString());
        var device = new Probe(_miioTransport.Object);
        var deviceInfo = await device.GetInfoAsync();
        deviceInfo.Network.Ip.Should().Be("192.168.1.100");
        deviceInfo.Wifi.Rssi.Should().Be(-35);
        deviceInfo.Wifi.Frequency.Should().Be(2437);
        deviceInfo.UptimeSeconds.Should().Be(502175);
    }

    [Theory]
    [InlineData("{\"error\":{\"code\":-4003,\"message\":\"unsupported\"}}")]
    [InlineData("{\"result\":[]}")]
    [InlineData("{\"result\":[{}]}")]
    [InlineData("{\"result\":[{\"code\":\"bad\"}]}")]
    [InlineData("not-json")]
    public async Task Invalid_Write_Response_Is_Contextual_And_Is_Not_Retried(string response)
    {
        var device = new Probe(_miioTransport.Object);
        _miioTransport.Setup(x => x.SendMessageAsync(It.Is<string>(s => s.Contains("set_properties")))).ReturnsAsync(response);
        Func<Task> write = device.WriteAsync;
        await write.Should().ThrowAsync<InvalidOperationException>().WithMessage("*2/1*");
        _miioTransport.Verify(x => x.SendMessageAsync(It.Is<string>(s => s.Contains("set_properties"))), Times.Once);
    }

    [Theory]
    [InlineData("{\"result\":[]}")]
    [InlineData("{\"result\":{}}")]
    [InlineData("{\"result\":{\"code\":\"bad\"}}")]
    [InlineData("{\"error\":{\"code\":-4003}}")]
    public async Task Invalid_Action_Response_Is_Contextual_And_Is_Not_Retried(string response)
    {
        var device = new Probe(_miioTransport.Object);
        _miioTransport.Setup(x => x.SendMessageAsync(It.Is<string>(s => s.Contains("action")))).ReturnsAsync(response);
        Func<Task> act = device.ActAsync;
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*siid: 2, aiid: 3*");
        _miioTransport.Verify(x => x.SendMessageAsync(It.Is<string>(s => s.Contains("action"))), Times.Once);
    }

    [Fact]
    public async Task Failed_Property_Write_Reports_Operation_Failure()
    {
        SetupSetProperties();
        SendResultMethod("set_properties", new { code = -4003 });
        var device = new Probe(_miioTransport.Object);
        Func<Task> write = device.WriteAsync;
        await write.Should().ThrowAsync<InvalidOperationException>().WithMessage("*2/1*");
    }

    [Fact]
    public async Task Failed_Action_Reports_Address()
    {
        _miioTransport.Setup(x => x.SendMessageAsync(It.Is<string>(s => s.Contains("action")))).ReturnsAsync("{\"result\":{\"code\":-4003}}");
        var device = new Probe(_miioTransport.Object);
        Func<Task> action = device.ActAsync;
        await action.Should().ThrowAsync<InvalidOperationException>().WithMessage("*siid: 2, aiid: 3*");
    }

    [Fact]
    public async Task Failed_Action_Of_Device_Without_Did_Does_Not_End_With_A_Dangling_For()
    {
        _miioTransport.Setup(x => x.SendMessageAsync(It.Is<string>(s => s.Contains("action")))).ReturnsAsync("{\"result\":{\"code\":-4003}}");
        var device = new ProbeWithoutDid(_miioTransport.Object);
        Func<Task> action = device.ActAsync;

        var exception = (await action.Should().ThrowAsync<InvalidOperationException>()).Which;

        exception.Message.Should().StartWith("Unable to call action siid: 2, aiid: 3").And.NotContain(" for ");
    }

    [Fact]
    public async Task Failed_Action_Of_Device_With_Did_Names_The_Did()
    {
        _miioTransport.Setup(x => x.SendMessageAsync(It.Is<string>(s => s.Contains("action")))).ReturnsAsync("{\"result\":{\"code\":-4003}}");
        var device = new Probe(_miioTransport.Object);
        Func<Task> action = device.ActAsync;

        await action.Should().ThrowAsync<InvalidOperationException>().WithMessage("Unable to call action siid: 2, aiid: 3 for test*");
    }

    private sealed class ProbeWithoutDid(IMiioTransport transport) : MiotGenericDevice(null, transport)
    {
        public Task ActAsync() => CallMiotActionAsync(2, 3, CancellationToken.None);
    }

    private sealed class Probe(IMiioTransport transport) : MiotGenericDevice("test", transport)
    {
        public Task WriteAsync() => SetMiotPropertyAsync(2, 1, true);
        public Task ActAsync() => CallMiotActionAsync(2, 3, CancellationToken.None);
    }
}
