using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiHomeLib.Devices;
using MiHomeLib.Helpers;
using MiHomeLib.MqttGateway;
using MiHomeLib.MqttGateway.Discovery;
using MiHomeUnitTests.Devices.Mqtt;
using Moq;
using Xunit;

namespace MiHomeUnitTests.Gateways.Mqtt;

public sealed class MqttGatewayDeviceListTests : MqttDeviceTestBase
{
    private const string GatewayDid = "gateway";
    private const string PlugDid = "lumi.plug-test";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);
    private readonly List<ZigBeeDeviceInfo> _listed = [];

    public MqttGatewayDeviceListTests()
    {
        _devicesDiscoverer.Setup(x => x.DiscoverZigBeeDevicesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => [.. _listed]);
        _devicesDiscoverer.Setup(x => x.DiscoverBleDevicesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _devicesDiscoverer.Setup(x => x.DiscoverMeshDevicesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _miioTransport.Setup(x => x.SendMessageAsync(It.Is<string>(msg => msg.Contains("get_device_prop"))))
            .ReturnsAsync("""{"code":0,"result":["off",5,2200,100,25]}""");
    }

    [Fact]
    public async Task Report_Of_A_Newly_Paired_Device_Starts_The_Discovery()
    {
        await using var gateway = CreateGateway();
        await gateway.DiscoverDevicesAsync();
        var discovered = new TaskCompletionSource<GatewaySubDeviceBase>(TaskCreationOptions.RunContinuationsAsynchronously);
        gateway.OnDeviceDiscoveredAsync += device => { discovered.TrySetResult(device); return Task.CompletedTask; };
        _listed.Add(new ZigBeeDeviceInfo(PlugDid, "lumi.plug"));

        Report(PlugDid);

        Assert.Equal(PlugDid, (await discovered.Task.WaitAsync(Timeout)).DeviceId);
        await DrainAsync(gateway);
        Assert.Single(gateway.GetDevices());
        VerifyReads(2);
    }

    [Fact]
    public async Task Device_That_Is_Never_Listed_Is_Looked_For_Three_Times()
    {
        await using var gateway = CreateGateway();
        await gateway.DiscoverDevicesAsync();

        for (var i = 0; i < 5; i++)
        {
            Report(PlugDid);
            await DrainAsync(gateway);
        }

        VerifyReads(4);
        Assert.Empty(gateway.GetDevices());
    }

    [Theory]
    [InlineData("unsupported", true, true)]
    [InlineData("lumi.0", true, false)]
    [InlineData(GatewayDid, true, false)]
    [InlineData(PlugDid, false, false)]
    public async Task Discovery_Is_Not_Repeated_For(string did, bool discoverNewDevices, bool unsupported)
    {
        await using var gateway = CreateGateway(discoverNewDevices);
        if (unsupported) _listed.Add(new ZigBeeDeviceInfo(did, "unsupported.model"));
        await gateway.DiscoverDevicesAsync();

        Report(did);
        await DrainAsync(gateway);

        VerifyReads(1);
        Assert.Empty(gateway.GetDevices());
    }

    [Fact]
    public async Task Unpaired_Device_Is_Removed_And_Disposed_After_The_Handlers()
    {
        await using var gateway = CreateGateway();
        var plug = await DiscoverPlugAsync(gateway);
        _listed.Clear();
        var removed = new TaskCompletionSource<GatewaySubDeviceBase>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        gateway.OnDeviceRemovedAsync += device => { removed.TrySetResult(device); return release.Task; };

        var discovery = gateway.DiscoverDevicesAsync();
        try
        {
            Assert.Same(plug, await removed.Task.WaitAsync(Timeout));
            Assert.Empty(gateway.GetDevices());
            plug.ParseData("[]");
        }
        finally { release.TrySetResult(); }
        await discovery.WaitAsync(Timeout);

        Assert.Throws<ObjectDisposedException>(() => plug.ParseData("[]"));
        VerifyReads(3);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Device_Missing_From_One_List_Or_Still_Reporting_Is_Kept(bool listedOnConfirmation)
    {
        await using var gateway = CreateGateway();
        var plug = await DiscoverPlugAsync(gateway);
        _devicesDiscoverer.SetupSequence(x => x.DiscoverZigBeeDevicesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([])
            .ReturnsAsync(() =>
            {
                if (listedOnConfirmation) return [.. _listed];
                Report(PlugDid);
                return [];
            });

        await gateway.DiscoverDevicesAsync();

        Assert.Same(plug, Assert.Single(gateway.GetDevices()));
        VerifyReads(3);
    }

    [Fact]
    public async Task Failed_Confirmation_Removes_Nothing_And_Does_Not_Fail_The_Discovery()
    {
        await using var gateway = CreateGateway();
        var plug = await DiscoverPlugAsync(gateway);
        var failure = new TimeoutException("Confirmation timed out.");
        _devicesDiscoverer.SetupSequence(x => x.DiscoverZigBeeDevicesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([])
            .ThrowsAsync(failure);

        await gateway.DiscoverDevicesAsync();

        Assert.Same(plug, Assert.Single(gateway.GetDevices()));
        Assert.Same(failure, Assert.Single(_loggerFactory.TakeErrors()));
    }

    [Fact]
    public async Task Removed_Device_Is_Discovered_Again_After_Pairing()
    {
        await using var gateway = CreateGateway();
        var original = await DiscoverPlugAsync(gateway);
        _listed.Clear();
        await gateway.DiscoverDevicesAsync();
        Assert.Empty(gateway.GetDevices());

        var pairedAgain = await DiscoverPlugAsync(gateway);

        Assert.NotSame(original, pairedAgain);
        Assert.Equal(original.DeviceId, pairedAgain.DeviceId);
    }

    private async Task<GatewaySubDeviceBase> DiscoverPlugAsync(MultimodeGateway gateway)
    {
        _listed.Add(new ZigBeeDeviceInfo(PlugDid, "lumi.plug"));
        await gateway.DiscoverDevicesAsync();
        return Assert.Single(gateway.GetDevices());
    }

    private MultimodeGateway CreateGateway(bool discoverNewDevices = true) =>
        new(GatewayDid, _miioTransport.Object, _mqttTransport.Object, _devicesDiscoverer.Object, _loggerFactory)
        {
            DiscoverNewDevices = discoverNewDevices,
            AutomaticDiscoveryDelay = TimeSpan.FromMilliseconds(10),
            AutomaticDiscoveryInterval = TimeSpan.Zero,
            RemovalConfirmationDelay = TimeSpan.FromMilliseconds(50)
        };

    private void Report(string did, int power = 90) =>
        _mqttTransport.Raise(x => x.OnMessageReceived += null, "zigbee/send",
            $$"""{"cmd":"report","did":"{{did}}","time":1794564562636,"params":[{"res_name":"0.12.85","value":{{power}}}]}""");

    private void VerifyReads(int times) => _devicesDiscoverer.Verify(
        x => x.DiscoverZigBeeDevicesAsync(It.IsAny<CancellationToken>()), Times.Exactly(times));

    private static Task DrainAsync(MultimodeGateway gateway) =>
        ((IEventTaskTracker)gateway).EventTasks.WhenCompleted().WaitAsync(Timeout);
}
