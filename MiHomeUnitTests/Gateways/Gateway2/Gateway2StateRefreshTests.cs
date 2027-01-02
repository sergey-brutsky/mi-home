using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MiHomeLib.Devices;
using Moq;
using Xunit;

namespace MiHomeUnitTests.Gateways.Gateway2;

public sealed class Gateway2StateRefreshTests : Gateway2TestBase
{
    private const string Door = "158d0000000001";
    private const string Button = "158d0000000002";
    private readonly List<string> _events = [];

    private async Task LoseAndRestoreTheGatewayAsync(string doorStatus)
    {
        SetupIdList(Door, Button);
        SetupReadAnswers(_gatewaySid, ReadAck(_gatewaySid, "gateway", "{}"), 1, 2);
        SetupReadAnswers(Button, ReadAck(Button, "switch", """{"voltage":"3000"}"""), 1);
        var reads = 0;
        _messageTransport.Setup(x => x.SendRead(Door)).Callback(() =>
            RaiseMessage(ReadAck(Door, "magnet", $$"""{"voltage":"3000","status":"{{(++reads == 1 ? "close" : doorStatus)}}"}""")));
        await _gateway.DiscoverDevicesAsync();
        _gateway.OnDeviceEventAsync += item => { lock (_events) _events.Add(item.EventName); return Task.CompletedTask; };

        _gateway.UtcNow = () => DateTime.UtcNow.AddMinutes(1).AddSeconds(1);
        _gateway.CheckAvailability();
        await WaitForMessageAsync(() => _gateway.IsAvailable == true && reads == 2 && _gateway.AwaitedReadCount == 0);
        // Answers are applied in order: this report comes after the answer of the door.
        RaiseMessage(ReadAck(Button, "switch", """{"status":"click"}""").Replace("read_ack", "report"));
        await WaitForMessageAsync(() => { lock (_events) return _events.Contains("OnClickAsync"); });
    }

    [Fact]
    public async Task Change_Missed_During_The_Outage_Is_Read_And_Raises_Events()
    {
        await LoseAndRestoreTheGatewayAsync("open");

        Assert.Equal(WindowDoorSensorBase.DoorWindowContactState.Opened, _gateway.GetDeviceById<XiaomiWindowDoorSensor>(Door).Contact);
        Assert.Equal(["OnOpenAsync", "OnContactChangedAsync", "OnClickAsync"], _events);
        VerifyReads(Button, 1);
    }

    [Fact]
    public async Task Unchanged_State_Raises_No_Events()
    {
        await LoseAndRestoreTheGatewayAsync("close");

        Assert.Equal(["OnClickAsync"], _events);
    }

    [Fact]
    public async Task Repeated_Discovery_Does_Not_Repeat_Events_Of_An_Unchanged_State()
    {
        SetupIdList(Door);
        SetupReadAnswers(_gatewaySid, ReadAck(_gatewaySid, "gateway", "{}"), 1, 2);
        SetupReadAnswers(Door, ReadAck(Door, "smoke", """{"voltage":"3000","alarm":"1","density":"5"}"""), 1, 2);
        await _gateway.DiscoverDevicesAsync();
        _gateway.OnDeviceEventAsync += item => { lock (_events) _events.Add(item.EventName); return Task.CompletedTask; };

        await _gateway.DiscoverDevicesAsync();

        VerifyReads(Door, 2);
        Assert.Empty(_events);
    }

    [Fact]
    public async Task Silent_Device_Does_Not_Block_The_Next_Discovery()
    {
        SetupIdList(Door);
        SetupReadAnswers(_gatewaySid, ReadAck(_gatewaySid, "gateway", "{}"), 1, 2, 3);
        SetupReadAnswers(Door, ReadAck(Door, "magnet", """{"status":"open"}"""), 1, 5);
        await _gateway.DiscoverDevicesAsync();
        _gateway.UtcNow = () => DateTime.UtcNow.AddMinutes(1).AddSeconds(1);

        _gateway.CheckAvailability();
        await WaitForMessageAsync(() => _loggerFactory.Entries.Any(x => x.Message.Contains("its state is updated by its next report")));
        await _gateway.DiscoverDevicesAsync().WaitAsync(TimeSpan.FromSeconds(2));

        VerifyReads(Door, 5);
    }
}
