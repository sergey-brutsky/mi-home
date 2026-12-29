using System;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using MiHomeLib.Devices;
using MiHomeLib.XiaomiGateway2;
using Moq;
using Xunit;

namespace MiHomeUnitTests.Gateways.Gateway2;

public sealed class Gateway2ForeignGatewayTests : Gateway2TestBase
{
    private const string OtherAddress = "192.168.1.99";

    [Fact]
    public async Task Lost_Discovery_Request_Is_Repeated()
    {
        _gateway.DiscoveryTimeout = TimeSpan.FromSeconds(2);
        _gateway.DiscoveryRepeatInterval = TimeSpan.FromMilliseconds(50);
        SetupReadAnswers(_gatewaySid, ReadAck(_gatewaySid, "gateway", "{}"), 1);
        var sends = 0;
        _messageTransport.Setup(transport => transport.SendDiscover()).Callback(() =>
        {
            if (++sends == 2) RaiseGatewayMessage("get_id_list_ack", _gatewaySid, "[]");
        });

        await _gateway.DiscoverDevicesAsync();

        _messageTransport.Verify(transport => transport.SendDiscover(), Times.Exactly(2));
    }

    [Fact]
    public async Task Device_Of_Another_Gateway_Is_Not_Added()
    {
        await DiscoverGatewayAsync();
        Report("foreign", "plug", """{"status":"on"}""", OtherAddress);
        Report("own", "plug", """{"status":"on"}""");
        await DrainReportsAsync();
        _gateway.GetDevices().Select(device => device.DeviceId).Should().Equal("own");
    }

    [Fact]
    public async Task Rejected_Key_Of_Another_Gateway_Does_Not_Drop_The_Developer_Key()
    {
        await DiscoverGatewayAsync();
        var writer = (IGateway2Writer)_gateway;
        await writer.WriteAsync("own", "plug", default, ("status", "on"));
        RaiseMessage(ReadAck("foreign", "plug", """{"error":"Invalid key"}""")
            .Replace("read_ack", "write_ack"), OtherAddress);
        await DrainReportsAsync();
        await writer.WriteAsync("own", "plug", default, ("status", "off"));
        DeveloperKeyRequests().Should().Be(1);
    }

    [Fact]
    public async Task Listed_And_Known_Devices_Are_Accepted_From_Any_Address()
    {
        await DiscoverGatewayAsync("listed");
        Report("listed", "plug", """{"status":"on"}""", OtherAddress);
        Report("known", "plug", """{"status":"on"}""");
        Report("known", "plug", """{"status":"off"}""", OtherAddress);
        await DrainReportsAsync();
        _gateway.GetDevices().Select(device => device.DeviceId).Should().Equal("listed", "known");
        ((ISwitchable)_gateway.GetDeviceById<XiaomiMiSmartPowerPlugCN>("known")).IsOn.Should().BeFalse();
    }

    [Fact]
    public async Task New_Address_Of_The_Gateway_Is_Accepted_After_Its_Own_Message()
    {
        await DiscoverGatewayAsync();
        Report(_gatewaySid, "gateway", """{"rgb":1}""", OtherAddress);
        Report("new-address", "plug", """{"status":"on"}""", OtherAddress);
        await DrainReportsAsync(2, OtherAddress);
        _gateway.GetDevices().Select(device => device.DeviceId).Should().Equal("new-address");
    }

    private async Task DiscoverGatewayAsync(params string[] sids)
    {
        SetupIdList(sids);
        SetupReadAnswers(_gatewaySid, ReadAck(_gatewaySid, "gateway", "{}"), 1);
        await _gateway.DiscoverDevicesAsync();
    }

    private void Report(string sid, string model, string data, string source = null) =>
        RaiseMessage(ReadAck(sid, model, data).Replace("read_ack", "report"), source);

    private async Task DrainReportsAsync(int rgb = 1, string source = null)
    {
        Report(_gatewaySid, "gateway", $$"""{"rgb":{{rgb}}}""", source);
        await WaitForMessageAsync(() => _gateway.Rgb == rgb);
    }
}
