using MiHomeUnitTests.Infrastructure;
using MiHomeLib.Helpers;
using System.Threading.Tasks;
using Xunit;
using MiHomeLib.MiioDevices;
using Moq;
using FluentAssertions;
using System.Threading;
using System.Globalization;
using MiHomeLib;

namespace MiHomeUnitTests.Devices.Miio;

public class XiaomiRobotVacuumCleanerV1Tests: MiioDeviceTestBase
{
    [Theory]
    [InlineData("{\"error\":{\"code\":-1}}")]
    [InlineData("{\"result\":[]}")]
    [InlineData("{\"result\":[null]}")]
    [InlineData("{\"result\":[{}]}")]
    [InlineData("{\"result\":[{\"state\":\"bad\"}]}")]
    [InlineData("not-json")]
    public async Task Invalid_Status_Response_Reports_The_Operation(string response)
    {
        _miioTransport.Setup(value => value.SendMessageAsync(It.IsAny<string>())).ReturnsAsync(response);
        System.Func<Task> read = () => _miRobot.GetStatusAsync();
        await read.Should().ThrowAsync<System.InvalidOperationException>().WithMessage("*status*");
    }

    [Theory]
    [InlineData("battery", "null")]
    [InlineData("fan_power", "\"bad\"")]
    [InlineData("clean_time", "{}")]
    [InlineData("clean_area", "2147483648")]
    [InlineData("state", "[]")]
    public async Task Invalid_Status_Value_Identifies_The_Field(string field, string invalidValue)
    {
        var status = System.Text.Json.Nodes.JsonNode.Parse("{\"state\":8,\"battery\":100,\"fan_power\":60,\"clean_time\":729,\"clean_area\":9795000}");
        status[field] = System.Text.Json.Nodes.JsonNode.Parse(invalidValue);
        var response = new System.Text.Json.Nodes.JsonObject { ["result"] = new System.Text.Json.Nodes.JsonArray(status) };
        _miioTransport.Setup(value => value.SendMessageAsync(It.IsAny<string>())).ReturnsAsync(response.ToJsonString());
        System.Func<Task> read = () => _miRobot.GetStatusAsync();

        await read.Should().ThrowAsync<System.InvalidOperationException>().WithMessage($"*status*{field}*");
    }

    [Fact]
    public async Task Status_Accepts_Numeric_Strings()
    {
        _miioTransport.Setup(value => value.SendMessageAsync(It.IsAny<string>())).ReturnsAsync(
            "{\"result\":[{\"state\":\"8\",\"battery\":\"100\",\"fan_power\":\"60\",\"clean_time\":\"729\",\"clean_area\":\"9795000\"}]}");

        var status = await _miRobot.GetStatusAsync();
        status.State.Should().Be(XiaomiRobotVacuumCleanerV1.Status.Charging);
        status.BatteryPercent.Should().Be(100);
    }

    private readonly XiaomiRobotVacuumCleanerV1 _miRobot;

    public XiaomiRobotVacuumCleanerV1Tests()
    {
        _miRobot = new XiaomiRobotVacuumCleanerV1(_miioTransport.Object);
    }

    [Fact]
    public void ToString_Describes_The_Device_Without_A_Request()
    {
        var description = _miRobot.ToString();

        description.Should().Be($"Model: SDJQR02RR rockrobo.vacuum.v1, Ip: {_miioTransport.Object.Ip}");
        _miioTransport.Verify(transport => transport.SendMessageAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Status_Reads_Every_Value()
    {
        SendResultMethod("get_status", new
        {
            msg_ver = 8,
            msg_seq = 54,
            state = 8,
            battery = 100,
            clean_time = 729,
            clean_area = 9795000,
            error_code = 0,
            map_present = 1,
            in_cleaning = 0,
            fan_power = 60,
            dnd_enabled = 0
        });

        var status = await _miRobot.GetStatusAsync();

        VerifyMethod("get_status", string.Empty);
        status.Should().Be(new XiaomiRobotVacuumCleanerV1.DeviceStatus(XiaomiRobotVacuumCleanerV1.Status.Charging, 100, 60, 729, 9.795f));
    }

    [Fact]
    public async Task FindMe_Sends_Command()
    {
        SendResultMethod("find_me", "ok");

        await _miRobot.FindMeAsync();

        VerifyMethod("find_me", string.Empty);
    }

    [Fact]
    public async Task Home_Pauses_Then_Sends_To_Charging()
    {
        // Arrange
        SendResultMethod("app_pause", "ok");
        var charge = new { result = new[] { "ok" }, id = 2 }.ToJson();
        var expectedCharge = new { id = 2, method = "app_charge", @params = new[] { string.Empty } }.ToJson();
        _miioTransport.Setup(x => x.SendMessageAsync(It.Is<string>(s => s.Contains("app_charge")))).ReturnsAsync(charge);

        // Act
        await _miRobot.GoHomeAsync();

        // Assert
        VerifyMethod("app_pause", string.Empty);
        _miioTransport.Verify(x => x.SendMessageAsync(expectedCharge), Times.Once());
    }

    [Fact]
    public async Task Start_Sends_Command()
    {
        SendResultMethod("app_start", "ok");

        await _miRobot.StartCleaningAsync();

        VerifyMethod("app_start", string.Empty);
    }

    [Fact]
    public async Task Stop_Sends_Command()
    {
        SendResultMethod("app_stop", "ok");

        await _miRobot.StopCleaningAsync();

        VerifyMethod("app_stop", string.Empty);
    }

    [Fact]
    public async Task Pause_Sends_Command()
    {
        SendResultMethod("app_pause", "ok");

        await _miRobot.PauseAsync();

        VerifyMethod("app_pause", string.Empty);
    }

    [Fact]
    public async Task Spot_Sends_Command()
    {
        SendResultMethod("app_spot", "ok");

        await _miRobot.StartSpotCleaningAsync();

        VerifyMethod("app_spot", string.Empty);
    }
}
