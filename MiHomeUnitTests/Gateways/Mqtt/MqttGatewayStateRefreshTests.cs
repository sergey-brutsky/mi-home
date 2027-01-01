using System;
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

public sealed class MqttGatewayStateRefreshTests : MqttDeviceTestBase
{
    private const string Did = "lumi.plug-test";
    private const string Initial = """{"code":0,"result":["off",5,2200,100,25]}""";
    private const string Changed = """{"code":0,"result":["on",60,2200,100,25]}""";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);
    private readonly Mock<IMqttConnectionEvents> _events;
    private readonly MultimodeGateway _gateway;

    public MqttGatewayStateRefreshTests()
    {
        _events = _mqttTransport.As<IMqttConnectionEvents>();
        _devicesDiscoverer.Setup(x => x.DiscoverZigBeeDevicesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ZigBeeDeviceInfo(Did, "lumi.plug")]);
        _devicesDiscoverer.Setup(x => x.DiscoverBleDevicesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _devicesDiscoverer.Setup(x => x.DiscoverMeshDevicesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        Respond(() => Task.FromResult(Initial));
        _gateway = new MultimodeGateway("gateway", _miioTransport.Object, _mqttTransport.Object, _devicesDiscoverer.Object, _loggerFactory);
    }

    [Fact]
    public async Task Changes_Missed_During_The_Outage_Are_Read_And_Raise_Events()
    {
        var plug = await DiscoverPlugAsync();
        var state = Signal();
        var power = Signal();
        int states = 0, powers = 0, other = 0;
        plug.OnStateChangeAsync += _ => { Interlocked.Increment(ref states); return Complete(state); };
        plug.OnLoadPowerChangeAsync += _ => { Interlocked.Increment(ref powers); return Complete(power); };
        plug.OnLinkQualityChangeAsync += _ => { Interlocked.Increment(ref other); return Task.CompletedTask; };
        plug.OnChipTemperatureChangeAsync += _ => { Interlocked.Increment(ref other); return Task.CompletedTask; };
        Respond(() => Task.FromResult(Changed));

        Restore();
        await Task.WhenAll(state.Task, power.Task).WaitAsync(Timeout);
        Restore(); // Reading the same values again does not raise an event.
        await DrainAsync();

        Assert.Equal(XiaomiMiSmartPowerPlugCN.PlugState.On, plug.State);
        Assert.Equal(60, plug.LoadPower);
        Assert.Equal(1, states);
        Assert.Equal(1, powers);
        Assert.Equal(0, other);
        Assert.Null(plug.LastTimeMessageReceived);
    }

    [Fact]
    public async Task Report_Received_During_The_Read_Is_Not_Overwritten()
    {
        var plug = await DiscoverPlugAsync();
        var entered = Signal();
        var response = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        Respond(() => { entered.TrySetResult(); return response.Task; });

        Restore();
        await entered.Task.WaitAsync(Timeout);
        try
        {
            _mqttTransport.Raise(x => x.OnMessageReceived += null, "zigbee/send",
                $$"""{"cmd":"report","did":"{{Did}}","time":1794564562636,"params":[{"res_name":"0.12.85","value":90}]}""");
        }
        finally { response.TrySetResult(Changed); }
        await DrainAsync();

        Assert.Equal(90, plug.LoadPower);
    }

    [Fact]
    public async Task Restored_Event_Does_Not_Wait_For_The_Read_And_The_Read_Survives_A_Timeout()
    {
        var plug = await DiscoverPlugAsync();
        var restored = Signal();
        var entered = Signal();
        var response = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _gateway.OnConnectionRestoredAsync += () => Complete(restored);
        Respond(() => { entered.TrySetResult(); return response.Task; });

        Restore();
        try { await Task.WhenAll(restored.Task, entered.Task).WaitAsync(Timeout); }
        finally { response.TrySetException(new TimeoutException("Gateway did not respond.")); }
        await DrainAsync();

        Respond(() => Task.FromResult(Changed));
        var changed = Signal();
        plug.OnStateChangeAsync += _ => Complete(changed);
        Restore();
        await changed.Task.WaitAsync(Timeout);
        Assert.Equal(XiaomiMiSmartPowerPlugCN.PlugState.On, plug.State);
    }

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static Task Complete(TaskCompletionSource signal)
    {
        signal.TrySetResult();
        return Task.CompletedTask;
    }

    private async Task<XiaomiMiSmartPowerPlugCN> DiscoverPlugAsync()
    {
        await _gateway.DiscoverDevicesAsync();
        return _gateway.GetDeviceById<XiaomiMiSmartPowerPlugCN>(Did);
    }

    private void Respond(Func<Task<string>> response) =>
        _miioTransport.Setup(x => x.SendMessageAsync(It.Is<string>(msg => msg.Contains("get_device_prop")))).Returns(response);

    private void Restore() => _events.Raise(x => x.ConnectionRestored += null);

    private Task DrainAsync() => ((IEventTaskTracker)_gateway).EventTasks.WhenCompleted().WaitAsync(Timeout);

    public override void Dispose()
    {
        _gateway.Dispose();
        base.Dispose();
    }
}
