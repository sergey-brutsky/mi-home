using System;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using MiHomeLib.MqttGateway;
using MiHomeUnitTests.Devices.Mqtt;
using Moq;
using Xunit;

namespace MiHomeUnitTests.Gateways.Mqtt;

// Getters of MQTT gateways name the property and the received value when the gateway reports something unexpected
public class MqttGatewayUnexpectedValueTests : MqttDeviceTestBase
{
    private const string GW_DID = "216264671";

    private MultimodeGateway CreateMultimodeGateway() =>
        new(GW_DID, _miioTransport.Object, _mqttTransport.Object, _devicesDiscoverer.Object, _loggerFactory);

    private static async Task ShouldReportInvalidValue(Func<Task> read, int siid, int piid)
    {
        var exception = (await read.Should().ThrowExactlyAsync<InvalidOperationException>()).Which;
        exception.Message.Should().Contain($"{siid}/{piid}").And.Contain("abc");
        exception.InnerException.Should().BeOfType<FormatException>();
    }

    [Fact]
    public async Task MultimodeGateway_Getter_With_Non_Numeric_Value_Throws_InvalidOperationException()
    {
        SetupGetProperties((6, 6, GW_DID, "abc"));
        var gateway = CreateMultimodeGateway();

        await ShouldReportInvalidValue(() => gateway.GetLedEnabledAsync(), 6, 6);
    }

    [Fact]
    public async Task MqttGatewayBase_Getter_With_Non_Numeric_Value_Throws_InvalidOperationException()
    {
        SetupGetProperties((7, 1, GW_DID, "abc"));
        var gateway = CreateMultimodeGateway();

        await ShouldReportInvalidValue(() => gateway.GetAccidentalDeletionEnabledAsync(), 7, 1);
    }

    [Fact]
    public async Task AqaraHubE1China_Getter_With_Non_Numeric_Value_Throws_InvalidOperationException()
    {
        SetupGetProperties((6, 1, GW_DID, "abc"));
        var gateway = new AqaraHubE1China(GW_DID, _miioTransport.Object, _mqttTransport.Object, _devicesDiscoverer.Object, _loggerFactory);

        await ShouldReportInvalidValue(() => gateway.GetNightModeEnabledAsync(), 6, 1);
    }

    [Fact]
    public async Task MultimodeGateway2Base_Getter_With_Non_Numeric_Value_Throws_InvalidOperationException()
    {
        SetupGetProperties((2, 1, GW_DID, "abc"));
        var gateway = new Mock<MultimodeGateway2Base>(GW_DID, _miioTransport.Object, _mqttTransport.Object,
            _devicesDiscoverer.Object, _loggerFactory) { CallBase = true }.Object;

        await ShouldReportInvalidValue(() => gateway.GetAccessModeAsync(), 2, 1);
    }

    [Theory]
    [InlineData("night", "6/2", "abc")]
    [InlineData("night", "6/2", "25:00-07:00")]
    [InlineData("do-not-disturb", "6/2", "abc")]
    [InlineData("do-not-disturb", "6/2", "25:00-07:00")]
    [InlineData("hotspot", "19/4", "abc")]
    public async Task Composite_Getter_With_Invalid_Value_Throws_InvalidOperationException(string getter, string property, string value)
    {
        var ids = property.Split('/').Select(int.Parse).ToArray();
        SetupGetProperties((ids[0], ids[1], GW_DID, value));
        var hub = new AqaraHubE1China(GW_DID, _miioTransport.Object, _mqttTransport.Object, _devicesDiscoverer.Object, _loggerFactory);
        var gateway2 = new Mock<MultimodeGateway2Base>(GW_DID, _miioTransport.Object, _mqttTransport.Object,
            _devicesDiscoverer.Object, _loggerFactory) { CallBase = true }.Object;
        Func<Task> read = getter switch
        {
            "night" => () => hub.GetNightModeEffectiveHoursAsync(),
            "hotspot" => () => hub.GetHotspotClientsAsync(),
            _ => () => gateway2.GetDoNotDisturbEffectiveTimeAsync(),
        };

        var exception = (await read.Should().ThrowExactlyAsync<InvalidOperationException>()).Which;

        exception.Message.Should().Contain($"property {property} ").And.Contain($"'{value}'");
        exception.InnerException.Should().BeOfType<FormatException>();
    }

    [Fact]
    public async Task Undefined_Arming_Mode_Is_Returned_With_One_Warning()
    {
        SetupGetProperties((3, 1, GW_DID, 7));
        var gateway = CreateMultimodeGateway();

        var mode = await gateway.GetArmingModeAsync();

        mode.Should().Be((MultimodeGateway.ArmingModeValue)7);
        _loggerFactory.Entries
            .Where(entry => entry.Level == LogLevel.Warning)
            .Should().ContainSingle()
            .Which.Message.Should().Contain("3/1").And.Contain("ArmingModeValue");
    }

    [Fact]
    public async Task Repeated_Undefined_Value_Is_Warned_Once()
    {
        SetupGetProperties((3, 1, GW_DID, 7));
        using var gateway = CreateMultimodeGateway();

        (await gateway.GetArmingModeAsync()).Should().Be((MultimodeGateway.ArmingModeValue)7);
        (await gateway.GetArmingModeAsync()).Should().Be((MultimodeGateway.ArmingModeValue)7);

        _loggerFactory.Entries.Where(entry => entry.Message.Contains("ArmingModeValue"))
            .Select(entry => entry.Level).Should().Equal(LogLevel.Warning, LogLevel.Debug);
    }

    [Fact]
    public async Task Undefined_Arming_Mode_Argument_Throws_Before_Request()
    {
        SetupGetProperties((3, 9, GW_DID, 0));
        var gateway = CreateMultimodeGateway();

        Func<Task> read = () => gateway.GetDelayTimeForArmingModeAsync((MultimodeGateway.ArmingModeValue)9);

        await read.Should().ThrowExactlyAsync<ArgumentOutOfRangeException>().WithParameterName("armingMode");
        _miioTransport.Verify(x => x.SendMessageAsync(It.Is<string>(s => s.Contains("get_properties"))), Times.Never());
    }

    [Theory]
    [InlineData("delay")]
    [InlineData("duration")]
    [InlineData("volume")]
    public async Task Undefined_Arming_Mode_Argument_Of_Setter_Throws_Before_Request(string setter)
    {
        SetupSetProperties();
        var gateway = CreateMultimodeGateway();
        var mode = (MultimodeGateway.ArmingModeValue)9;

        Func<Task> write = setter switch
        {
            "delay" => () => gateway.SetDelayTimeForArmingModeAsync(mode, 10),
            "duration" => () => gateway.SetAlarmDurationForArmingModeAsync(mode, 10),
            _ => () => gateway.SetAlarmVolumeForArmingModeAsync(mode, MultimodeGateway.VolumeLevelValue.Low),
        };

        await write.Should().ThrowExactlyAsync<ArgumentOutOfRangeException>().WithParameterName("armingMode");
        _miioTransport.Verify(x => x.SendMessageAsync(It.Is<string>(s => s.Contains("set_properties"))), Times.Never());
    }
}
