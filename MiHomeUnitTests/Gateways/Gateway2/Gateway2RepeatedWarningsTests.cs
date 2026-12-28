using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Xunit;

namespace MiHomeUnitTests.Gateways.Gateway2;

public sealed class Gateway2RepeatedWarningsTests : Gateway2TestBase
{
    private async Task DiscoverGatewayAsync()
    {
        SetupIdList();
        SetupReadAnswers(_gatewaySid, ReadAck(_gatewaySid, "gateway", "{}"), 1);
        await _gateway.DiscoverDevicesAsync();
    }

    private LogLevel[] Levels(string text) =>
        _loggerFactory.Entries.Where(x => x.Message.Contains(text)).Select(x => x.Level).ToArray();

    [Fact]
    public async Task Unknown_Command_Is_Warned_Once_And_Own_Requests_Are_Not_Reported()
    {
        await DiscoverGatewayAsync();

        RaiseMessage("""{"cmd":"read","sid":"test"}""");
        RaiseMessage("""{"cmd":"iam","sid":"test"}""");
        RaiseMessage("""{"cmd":"iam","sid":"test"}""");
        RaiseGatewayMessage("report", _gatewaySid, """{"rgb":1}""");
        await WaitForMessageAsync(() => _gateway.Rgb == 1);

        Levels("Command 'read'").Should().BeEmpty();
        Levels("Command 'iam'").Should().Equal(LogLevel.Warning, LogLevel.Debug);
    }

    [Fact]
    public async Task Repeated_Report_Of_An_Unsupported_Model_Is_Warned_Once()
    {
        await DiscoverGatewayAsync();

        RaiseMessage(ReadAck("unsupported-1", "unknown.model", "{}").Replace("read_ack", "report"));
        RaiseMessage(ReadAck("unsupported-2", "unknown.model", "{}").Replace("read_ack", "report"));
        RaiseMessage(ReadAck("unsupported-3", "other.model", "{}").Replace("read_ack", "report"));
        await WaitForMessageAsync(() => Levels("is not supported, please contribute").Length == 3);

        Levels("Model 'unknown.model' is not supported").Should().Equal(LogLevel.Warning, LogLevel.Debug);
        Levels("Model 'other.model' is not supported").Should().Equal(LogLevel.Warning);
    }

    [Fact]
    public async Task Repeated_Unsupported_Gateway_Property_Is_Warned_Once()
    {
        await DiscoverGatewayAsync();

        RaiseGatewayMessage("heartbeat", _gatewaySid, "{\"unknown_property\":1}");
        RaiseGatewayMessage("heartbeat", _gatewaySid, "{\"unknown_property\":2}");
        await WaitForMessageAsync(() => Levels("Gateway property 'unknown_property'").Length == 2);

        Levels("Gateway property 'unknown_property'").Should().Equal(LogLevel.Warning, LogLevel.Debug);
    }
}
