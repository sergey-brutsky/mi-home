using System;
using System.Text.Json;
using System.Threading.Tasks;
using MiHomeLib.Devices;
using MiHomeUnitTests.Infrastructure;
using Moq;
using Xunit;

namespace MiHomeUnitTests.Gateways.Gateway2;

public sealed class Gateway2DeviceRemovalTests : Gateway2TestBase
{
    private const string DeviceSid = "158d0000000001";

    public Gateway2DeviceRemovalTests()
    {
        _gateway.RemovalConfirmationDelay = TimeSpan.FromMilliseconds(50);
        _gateway.DiscoveryTimeout = TimeSpan.FromSeconds(1);
        _gateway.DiscoveryRepeatInterval = TimeSpan.FromMilliseconds(250);
        SetupReadAnswers(_gatewaySid, ReadAck(_gatewaySid, "gateway", "{}"), 1, 2);
        SetupReadAnswers(DeviceSid, ReadAck(DeviceSid, "magnet", """{"status":"open"}"""), 1);
        SetupIdList(DeviceSid);
    }

    [Fact]
    public async Task Unpaired_Device_Is_Removed_After_Two_Lists_Without_It()
    {
        await _gateway.DiscoverDevicesAsync();
        _messageTransport.Verify(x => x.SendDiscover(), Times.Once);
        var device = Assert.Single(_gateway.GetDevices());
        var removed = new TaskCompletionSource<GatewaySubDeviceBase>(TaskCreationOptions.RunContinuationsAsynchronously);
        _gateway.OnDeviceRemovedAsync += item => { removed.TrySetResult(item); return Task.CompletedTask; };
        SetupIdList();

        await _gateway.DiscoverDevicesAsync();

        _messageTransport.Verify(x => x.SendDiscover(), Times.Exactly(3));
        Assert.Same(device, await removed.Task.WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.Empty(_gateway.GetDevices());
        Assert.Throws<ObjectDisposedException>(() => device.ParseData("{}"));
    }

    [Fact]
    public async Task Device_In_The_Second_List_Is_Kept()
    {
        await _gateway.DiscoverDevicesAsync();
        var device = Assert.Single(_gateway.GetDevices());
        var reads = 0;
        _messageTransport.Setup(x => x.SendDiscover()).Callback(() =>
        {
            if (++reads == 1) List();
            else List(DeviceSid);
        });

        await _gateway.DiscoverDevicesAsync();

        Assert.Equal(2, reads);
        Assert.Same(device, Assert.Single(_gateway.GetDevices()));
    }

    [Fact]
    public async Task Device_That_Reports_Between_The_Lists_Is_Kept()
    {
        await _gateway.DiscoverDevicesAsync();
        var device = Assert.Single(_gateway.GetDevices());
        var reads = 0;
        _messageTransport.Setup(x => x.SendDiscover()).Callback(() =>
        {
            if (++reads == 2)
                RaiseMessage(ReadAck(DeviceSid, "magnet", """{"status":"close"}""").Replace("read_ack", "report"));
            List();
        });

        await _gateway.DiscoverDevicesAsync();

        Assert.Equal(2, reads);
        Assert.Same(device, Assert.Single(_gateway.GetDevices()));
    }

    [Fact]
    public async Task Unanswered_Confirmation_Removes_Nothing()
    {
        await _gateway.DiscoverDevicesAsync();
        var device = Assert.Single(_gateway.GetDevices());
        var reads = 0;
        _messageTransport.Setup(x => x.SendDiscover()).Callback(() =>
        {
            if (++reads == 1) List();
        });

        await _gateway.DiscoverDevicesAsync();

        Assert.True(reads >= 2);
        Assert.Same(device, Assert.Single(_gateway.GetDevices()));
    }

    private void List(params string[] sids) =>
        RaiseGatewayMessage("get_id_list_ack", _gatewaySid, JsonSerializer.Serialize(sids), "1234567890123456");
}
