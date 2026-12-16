using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using MiHomeLib.MqttGateway.Discovery;
using Xunit;

namespace MiHomeUnitTests.Gateways.Mqtt;

public class DiscoveryMessageBufferTests
{
    private const string Battery = """{"siid":2,"piid":1003,"value":65}""";
    private const string Click = """{"method":"event_occured","params":{"siid":3,"eiid":1012}}""";
    private readonly DiscoveryMessageBuffer _buffer = new();
    private readonly List<int> _received = new();

    public DiscoveryMessageBufferTests() => _buffer.Begin();

    private void Send(int index, string json, string did = "device")
    {
        using var document = JsonDocument.Parse(json);
        _buffer.DispatchOrBuffer(did, document.RootElement, _ => _received.Add(index), allowUnknown: true);
    }

    private void Replay()
    {
        _buffer.Confirm("device");
        _buffer.FinishConfirmation();
        _buffer.ReplayAndRemove("device", default);
        _buffer.End(_ => false);
        _buffer.ThrowIfFailed();
        _buffer.Count.Should().Be(0);
    }

    [Fact]
    public void Repeated_Readings_Are_Delivered_In_Order_Within_Limits()
    {
        Send(1, Battery);
        Send(2, Click);
        Send(3, Battery);
        Replay();
        _received.Should().Equal(1, 2, 3);
    }

    [Theory]
    [InlineData(Battery)]
    [InlineData("""{"cmd":"report","params":[{"res_name":"0.1.85","value":2300}]}""")]
    [InlineData("""{"cmd":"heartbeat","params":[{"res_list":[{"res_name":"8.0.2008","value":3150}]}]}""")]
    [InlineData("""{"method":"_async.ble_event","params":{"evt":[{"eid":4106,"edata":"41"}]}}""")]
    public void Full_Queue_Evicts_Oldest_Superseded_Reading_Before_Events(string reading)
    {
        _buffer.MaxMessages = 6;
        Send(1, Click);
        Send(2, reading);
        Send(3, reading);
        Send(4, Click);
        Replay();
        _received.Should().Equal(1, 3, 4);
    }

    [Theory]
    [InlineData(Click)]
    [InlineData("""{"cmd":"report","params":[{"res_name":"3.1.85","value":1}]}""")]
    [InlineData("""{"cmd":"report","params":[{"res_name":"8.0.2008","value":3150},{"res_name":"13.1.85","value":1}]}""")]
    [InlineData("""{"method":"_async.ble_event","params":{"evt":[{"eid":4119,"edata":"01"}]}}""")]
    public void Full_Queue_Preserves_Events_And_Mixed_Reports(string message)
    {
        _buffer.MaxMessages = 4;
        Send(1, message);
        Send(2, Click);
        Send(3, Battery);
        Send(4, Click);
        Replay();
        _received.Should().Equal(1, 2);
    }

    [Fact]
    public void Event_Takes_Priority_Over_A_Single_Reading()
    {
        _buffer.MaxMessages = 4;
        Send(1, Battery);
        Send(2, Click);
        Send(3, Click);
        Replay();
        _received.Should().Equal(2, 3);
    }

    [Fact]
    public void Full_Queue_Keeps_Last_Sample_Of_Each_Property()
    {
        _buffer.MaxMessages = 4;
        Send(1, Battery);
        Send(2, """{"siid":3,"piid":1001,"value":19}""");
        Send(3, """{"siid":3,"piid":1001,"value":21}""");
        Replay();
        _received.Should().Equal(1, 3);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Confirmed_Reports_Count_Only_Towards_The_Total_Limit(bool byteLimit)
    {
        if (byteLimit) _buffer.MaxBytes = 4 * Encoding.UTF8.GetByteCount(Click);
        else _buffer.MaxMessages = 4;
        Send(1, Click, "confirmed");
        Send(2, Click, "confirmed");
        _buffer.Confirm("confirmed");
        Send(3, Click);
        Send(4, Click);
        Send(5, Click);
        _buffer.ReplayAndRemove("confirmed", default);
        Replay();
        _received.Should().Equal(1, 2, 3, 4);
    }

    [Theory]
    [InlineData("""{"siid":2,"piid":1003,"value":150}""")]
    [InlineData("""{"siid":2,"piid":1003,"value":"bad"}""")]
    public void Invalid_Reading_Cannot_Evict_A_Valid_Sample(string invalid)
    {
        _buffer.MaxMessages = 4;
        Send(1, Battery);
        Send(2, Click);
        Send(3, invalid);
        Replay();
        _received.Should().Equal(1, 2);
    }

    [Fact]
    public void Invalid_Ble_Hex_Reading_Cannot_Evict_A_Valid_Sample()
    {
        _buffer.MaxMessages = 4;
        Send(1, """{"method":"_async.ble_event","params":{"evt":[{"eid":4106,"edata":"41"}]}}""");
        Send(2, Click);
        Send(3, """{"method":"_async.ble_event","params":{"evt":[{"eid":4106,"edata":"zz"}]}}""");
        Replay();
        _received.Should().Equal(1, 2);
    }

    [Fact]
    public void Byte_Limit_Rejects_Oversized_Report_And_Releases_Capacity_After_Replay()
    {
        _buffer.MaxBytes = 2 * Encoding.UTF8.GetByteCount(Battery);
        Send(1, Battery);
        Send(2, Battery);
        Send(3, Click);
        Replay();
        _buffer.Begin();
        Send(4, Battery);
        Replay();
        _received.Should().Equal(2, 4);
    }
}
