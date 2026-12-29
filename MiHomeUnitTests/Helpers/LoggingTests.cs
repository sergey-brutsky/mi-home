using System.Threading;
using MiHomeUnitTests.Devices.Mqtt;
using MiHomeUnitTests.Infrastructure;
using MiHomeLib.MqttGateway.Discovery;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoFixture;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MiHomeLib;
using MiHomeLib.MqttGateway;
using XiaomiSmartWirelessSwitch = MiHomeLib.Devices.XiaomiSmartWirelessSwitch;
using Moq;
using Xunit;

namespace MiHomeUnitTests.Helpers;

// The default factory is process-wide, these tests must not run in parallel with each other
[CollectionDefinition(nameof(LoggingTests), DisableParallelization = true)]
public class LoggingTestsCollection { }

[Collection(nameof(LoggingTests))]
public class LoggingTests : MqttDeviceTestBase
{
    private MultimodeGateway CreateGateway(ILoggerFactory loggerFactory)
    {
        _devicesDiscoverer.Setup(x => x.DiscoverZigBeeDevicesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([new ZigBeeDeviceInfo("switch-did", XiaomiSmartWirelessSwitch.LUMI_MQTT_MODEL)]);
        _devicesDiscoverer.Setup(x => x.DiscoverBleDevicesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _devicesDiscoverer.Setup(x => x.DiscoverMeshDevicesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _miioTransport
            .Setup(x => x.SendMessageAsync(It.Is<string>(s => s.Contains("get_device_prop"))))
            .ReturnsAsync("{\"code\":0,\"result\":[3032,100,192,88]}");

        return new MultimodeGateway("gw-did", _miioTransport.Object, _mqttTransport.Object, _devicesDiscoverer.Object, loggerFactory);
    }

    private void RaiseUnknownDidReport() =>
        _mqttTransport.Raise(x => x.OnMessageReceived += null, "zigbee/send",
            "{\"cmd\":\"report\",\"did\":\"unknown-did\",\"time\":1,\"params\":[]}");

    [Fact]
    public async Task Repeated_Unknown_Command_And_Topic_Are_Warned_Once()
    {
        using var gateway = CreateGateway(_loggerFactory);
        await gateway.DiscoverDevicesAsync();

        for (var i = 0; i < 2; i++)
        {
            _mqttTransport.Raise(x => x.OnMessageReceived += null, "zigbee/send", """{"cmd":"unknown-command"}""");
            _mqttTransport.Raise(x => x.OnMessageReceived += null, "unknown/topic", "{}");
        }

        _loggerFactory.Entries.Where(x => x.Message.Contains("Command/Method 'unknown-command'"))
            .Select(x => x.Level).Should().Equal(LogLevel.Warning, LogLevel.Debug);
        _loggerFactory.Entries.Where(x => x.Message.Contains("Topic 'unknown/topic'"))
            .Select(x => x.Level).Should().Equal(LogLevel.Warning, LogLevel.Debug);
    }

    [Fact]
    public void Repeated_Unknown_Click_Code_Is_Warned_Once()
    {
        using var cube = new MiHomeLib.Devices.AqaraCubeSensor("cube", 0, _loggerFactory);
        cube.InitializeProtocol(MiHomeLib.Protocols.DeviceProtocol.LumiMqtt);
        const string report = """[{"res_name":"13.1.85","value":9999}]""";

        cube.ParseData(report);
        cube.ParseData(report);

        _loggerFactory.Entries.Where(x => x.Message.Contains("Cube action code '9999'"))
            .Select(x => x.Level).Should().Equal(LogLevel.Warning, LogLevel.Debug);
    }

    [Fact]
    public async Task Gateway_Factory_Is_Used_By_Gateway_Processors_And_Devices()
    {
        using var gw = CreateGateway(_loggerFactory);
        await gw.DiscoverDevicesAsync();

        gw.GetDeviceById<XiaomiSmartWirelessSwitch>("switch-did").ParseData("[{\"res_name\":\"unknown.res\",\"value\":1}]");
        RaiseUnknownDidReport();

        var categories = _loggerFactory.Entries.Select(x => x.Category).Distinct().ToList();
        categories.Should().Contain(typeof(MultimodeGateway).FullName, "the gateway logs under its own type");
        categories.Should().Contain(typeof(XiaomiSmartWirelessSwitch).FullName, "devices log under their own type");
        categories.Should().Contain("MiHomeLib.MqttGateway.ActionProcessors.ZigbeeReportCommandProcessor");
    }

    [Fact]
    public async Task Incoming_Mqtt_Message_Is_Logged_At_Debug()
    {
        using var gw = CreateGateway(_loggerFactory);
        await gw.DiscoverDevicesAsync();

        RaiseUnknownDidReport();

        _loggerFactory.Entries
            .Where(x => x.Category == typeof(MultimodeGateway).FullName && x.Message.StartsWith("zigbee/send -->"))
            .Should().ContainSingle().Which.Level.Should().Be(LogLevel.Debug);
    }

    [Fact]
    public async Task Log_Messages_Are_Templates_With_Values_Filled_In()
    {
        using var gw = CreateGateway(_loggerFactory);
        await gw.DiscoverDevicesAsync();

        RaiseUnknownDidReport();

        var entry = _loggerFactory.Entries.Should().ContainSingle(x =>
            x.Level == LogLevel.Warning && x.Message == "Did 'unknown-did' is unknown. Cannot process 'report' command for this device.").Which;
        entry.OriginalFormat.Should().Be("Did '{Did}' is unknown. Cannot process '{Action}' command for this device.");
        entry.Properties.Should().Contain(new KeyValuePair<string, object>("Did", "unknown-did"))
            .And.Contain(new KeyValuePair<string, object>("Action", "report"));
    }

    [Fact]
    public async Task Repeated_Report_Of_The_Same_Unknown_Did_Is_Warned_Once()
    {
        using var gw = CreateGateway(_loggerFactory);
        await gw.DiscoverDevicesAsync();

        RaiseUnknownDidReport();
        RaiseUnknownDidReport();

        var entries = _loggerFactory.Entries.Where(x => x.Message.Contains("'unknown-did' is unknown")).ToList();
        entries.Select(x => x.Level).Should().Equal(LogLevel.Warning, LogLevel.Debug);
    }

    [Fact]
    public async Task Each_Unknown_Did_Is_Warned_Once()
    {
        using var gw = CreateGateway(_loggerFactory);
        await gw.DiscoverDevicesAsync();

        RaiseUnknownDidReport();
        _mqttTransport.Raise(x => x.OnMessageReceived += null, "zigbee/send",
            "{\"cmd\":\"report\",\"did\":\"other-unknown-did\",\"time\":1,\"params\":[]}");

        _loggerFactory.Entries.Count(x => x.Level == LogLevel.Warning && x.Message.Contains("is unknown")).Should().Be(2);
    }

    [Fact]
    public async Task Repeated_Unsupported_Device_Property_Is_Warned_Once()
    {
        using var gw = CreateGateway(_loggerFactory);
        await gw.DiscoverDevicesAsync();
        var device = gw.GetDeviceById<XiaomiSmartWirelessSwitch>("switch-did");

        device.ParseData("[{\"res_name\":\"unknown.res\",\"value\":1}]");
        device.ParseData("[{\"res_name\":\"unknown.res\",\"value\":1}]");
        device.ParseData("[{\"res_name\":\"other.res\",\"value\":1}]");

        _loggerFactory.Entries.Where(x => x.Message.Contains("is not supported for this device yet"))
            .Select(x => (x.Level, x.Message.Contains("unknown.res")))
            .Should().Equal((LogLevel.Warning, true), (LogLevel.Debug, true), (LogLevel.Warning, false));
    }

    [Fact]
    public async Task Default_Factory_Applies_To_Gateways_Created_Afterwards_Only()
    {
        using var gatewayBefore = CreateGateway(null);
        using var global = new ErrorRecordingLoggerFactory();
        var previousFactory = MiHomeLogging.Default;

        try
        {
            MiHomeLogging.SetLoggerFactory(global);
            using var gatewayAfter = CreateGateway(null);

            await gatewayAfter.DiscoverDevicesAsync();
            global.Entries.Should().Contain(x => x.Category == typeof(MultimodeGateway).FullName);

            var countAfterFirst = global.Entries.Count;
            await gatewayBefore.DiscoverDevicesAsync();
            global.Entries.Should().HaveCount(countAfterFirst, "a gateway keeps the factory it was created with");
        }
        finally
        {
            MiHomeLogging.SetLoggerFactory(previousFactory);
        }
    }

    [Fact]
    public void SetLoggerFactory_Rejects_Null()
    {
        var act = () => MiHomeLogging.SetLoggerFactory(null);

        act.Should().Throw<ArgumentNullException>();
    }
}
