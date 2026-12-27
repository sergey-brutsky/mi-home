using MiHomeLib.Protocols;
using MiHomeLib.MiioDevices;
using MiHomeLib.MiioDevices.Internal;
using System.Threading;
using MiHomeLib.Helpers;
using FluentAssertions;
using Moq;
using Xunit;
using AutoFixture;
using MiHomeLib.XiaomiGateway2;
using System.Threading.Tasks;
using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Linq;
using System.Collections.Generic;
using MiHomeLib;
using UnifiedTemperatureHumiditySensor = MiHomeLib.Devices.XiaomiTemperatureHumiditySensor;
using UnifiedAqaraTemperatureHumiditySensor = MiHomeLib.Devices.AqaraTemperatureHumiditySensor;
using UnifiedXiaomiSmartWirelessSwitch = MiHomeLib.Devices.XiaomiSmartWirelessSwitch;
using UnifiedXiaomiBluetoothHygrothermograph2 = MiHomeLib.Devices.XiaomiBluetoothHygrothermograph2;
using UnifiedAqaraWaterLeakSensor = MiHomeLib.Devices.AqaraWaterLeakSensor;

namespace MiHomeUnitTests.Gateways.Gateway2;

public class Gateway2CommandTests : Gateway2TestBase
{
    [Fact]
    public async Task GetInfo_Returns_Model_And_Firmware_When_Miio_Version_Is_Missing()
    {
        _miioTransport.Setup(transport => transport.SendMessageAsync(
                It.Is<string>(message => message.Contains("miIO.info"))))
            .ReturnsAsync("""
                {"result":{"model":"lumi.gateway.v3","fw_ver":"1.4.1_176","hw_ver":"MW300",
                "life":123,"mac":"02:00:00:00:00:01",
                "ap":{"ssid":"test","bssid":"02:00:00:00:00:02","rssi":-43},
                "netif":{"localIp":"192.0.2.10","mask":"255.255.255.0","gw":"192.0.2.1"}}}
                """);

        var info = await _gateway.GetInfoAsync();

        info.Model.Should().Be("lumi.gateway.v3");
        info.FirmwareVersion.Should().Be("1.4.1_176");
        info.MiioVersion.Should().BeEmpty();
    }

    [Fact]
    public async Task Write_Waits_For_A_Key_Change_And_Uses_The_New_Key()
    {
        var writer = (IGateway2Writer)_gateway;
        await writer.WriteAsync("initial", "plug", default, ("status", "on"));
        var response = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _miioTransport.Setup(transport => transport.SendMessageAsync(It.Is<string>(message => message.Contains("set_lumi_dpf_aes_key"))))
            .Returns(response.Task);

        var change = _gateway.SetDeveloperKeyAsync("0123456789abcdef");
        var write = writer.WriteAsync("waiting", "plug", default, ("status", "on"));
        try
        {
            write.IsCompleted.Should().BeFalse();
            _messageTransport.Verify(transport => transport.SendWrite("waiting", "plug", It.IsAny<string>(), It.IsAny<(string, string)[]>()), Times.Never);
        }
        finally
        {
            response.TrySetResult("{\"result\":[\"ok\"]}");
            await Task.WhenAll(change, write).WaitAsync(TimeSpan.FromSeconds(2));
        }

        _messageTransport.Verify(transport => transport.SendWrite("waiting", "plug", "0123456789abcdef", It.IsAny<(string, string)[]>()), Times.Once);
    }

    [Fact]
    public async Task Key_Change_Waits_For_An_Active_Udp_Write()
    {
        var writer = (IGateway2Writer)_gateway;
        await writer.WriteAsync("initial", "plug", default, ("status", "on"));
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new System.Threading.ManualResetEventSlim();
        _messageTransport.Setup(transport => transport.SendWrite("active", "plug", It.IsAny<string>(), It.IsAny<(string, string)[]>()))
            .Callback(() =>
            {
                entered.TrySetResult(true);
                release.Wait(TimeSpan.FromSeconds(2)).Should().BeTrue();
            });
        SendResultMethod("set_lumi_dpf_aes_key", "ok");
        var write = Task.Run(() => writer.WriteAsync("active", "plug", default, ("status", "on")));
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Task change = null;
        try
        {
            change = _gateway.SetDeveloperKeyAsync("0123456789abcdef");
            _miioTransport.Verify(transport => transport.SendMessageAsync(It.Is<string>(message => message.Contains("set_lumi_dpf_aes_key"))), Times.Never);
        }
        finally
        {
            release.Set();
            await write.WaitAsync(TimeSpan.FromSeconds(2));
            if (change is not null) await change.WaitAsync(TimeSpan.FromSeconds(2));
        }
    }

    [Fact]
    public async Task Failed_Key_Change_Preserves_The_Cache_And_Releases_The_Writer()
    {
        var writer = (IGateway2Writer)_gateway;
        await writer.WriteAsync("initial", "plug", default, ("status", "on"));
        _miioTransport.Setup(transport => transport.SendMessageAsync(It.Is<string>(message => message.Contains("set_lumi_dpf_aes_key"))))
            .ReturnsAsync("{\"error\":{\"code\":-1,\"message\":\"failed\"}}");
        Func<Task> change = () => _gateway.SetDeveloperKeyAsync("0123456789abcdef");

        await change.Should().ThrowAsync<InvalidOperationException>();
        await writer.WriteAsync("after-failure", "plug", default, ("status", "on")).WaitAsync(TimeSpan.FromSeconds(2));

        DeveloperKeyRequests().Should().Be(1);
        _messageTransport.Verify(transport => transport.SendWrite("after-failure", "plug", "f40e1b285fes68cd", It.IsAny<(string, string)[]>()), Times.Once);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public async Task Invalid_Command_Ranges_Identify_The_Parameter(int value)
    {
        var light = (await _gateway.Awaiting(gateway => gateway.EnableLightAsync(0, 0, 0, value))
            .Should().ThrowAsync<ArgumentOutOfRangeException>()).Which;
        light.ParamName.Should().Be("brightness");
        light.ActualValue.Should().Be(value);
        var sound = (await _gateway.Awaiting(gateway => gateway.PlaySoundAsync(0, value))
            .Should().ThrowAsync<ArgumentOutOfRangeException>()).Which;
        sound.ParamName.Should().Be("volume");
        sound.ActualValue.Should().Be(value);
        var radio = (await _gateway.Awaiting(gateway => gateway.PlayRadioAsync(1024, value))
            .Should().ThrowAsync<ArgumentOutOfRangeException>()).Which;
        radio.ParamName.Should().Be("volume");
        radio.ActualValue.Should().Be(value);
    }

    [Fact]
    public async Task Concurrent_First_Writes_Request_The_Developer_Key_Once()
    {
        var response = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _miioTransport.Setup(transport => transport.SendMessageAsync(It.Is<string>(message => message.Contains("get_lumi_dpf_aes_key"))))
            .Returns(response.Task);
        var writer = (IGateway2Writer)_gateway;

        var first = writer.WriteAsync("plug-1", "plug", default, ("status", "on"));
        var second = writer.WriteAsync("plug-2", "plug", default, ("status", "off"));
        DeveloperKeyRequests().Should().Be(1);
        response.SetResult("{\"result\":[\"f40e1b285fes68cd\"]}");
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(2));

        DeveloperKeyRequests().Should().Be(1);
        _messageTransport.Verify(transport => transport.SendWrite("plug-1", "plug", "f40e1b285fes68cd", It.IsAny<(string, string)[]>()), Times.Once);
        _messageTransport.Verify(transport => transport.SendWrite("plug-2", "plug", "f40e1b285fes68cd", It.IsAny<(string, string)[]>()), Times.Once);
    }

    [Fact]
    public void Constructor_Does_Not_Request_Developer_Key()
    {
        DeveloperKeyRequests().Should().Be(0, "the key is needed only for write commands");
    }

    [Fact]
    public async Task Developer_Key_Is_Requested_Once_On_First_Write_And_Cached()
    {
        var writer = (MiHomeLib.XiaomiGateway2.IGateway2Writer)_gateway;

        await writer.WriteAsync("plug-1", "plug", default, ("status", "on"));
        await writer.WriteAsync("plug-1", "plug", default, ("status", "off"));

        DeveloperKeyRequests().Should().Be(1);
        _messageTransport.Verify(x => x.SendWrite("plug-1", "plug", "f40e1b285fes68cd", It.IsAny<(string, string)[]>()), Times.Exactly(2));
    }

    [Fact]
    public async Task Failed_Developer_Key_Request_Is_Not_Cached()
    {
        _miioTransport.Reset();
        _miioTransport.SetupSequence(x => x.SendMessageAsync(It.Is<string>(s => s.Contains("get_lumi_dpf_aes_key"))))
            .Returns(Task.FromResult("{\"result\":[\"\"],\"id\":1}"))
            .Returns(Task.FromResult("{\"result\":[\"f40e1b285fes68cd\"],\"id\":2}"));
        var writer = (MiHomeLib.XiaomiGateway2.IGateway2Writer)_gateway;

        Func<Task> write = () => writer.WriteAsync("plug-1", "plug", default, ("status", "on"));
        await write.Should().ThrowAsync<InvalidOperationException>().WithMessage("*developer key*");
        await writer.WriteAsync("plug-1", "plug", default, ("status", "on"));

        DeveloperKeyRequests().Should().Be(2);
        _messageTransport.Verify(x => x.SendWrite("plug-1", "plug", "f40e1b285fes68cd", It.IsAny<(string, string)[]>()), Times.Once);
    }

    [Fact]
    public async Task SetDeveloperKey_Replaces_The_Cached_Key_Without_A_Request()
    {
        SendResultMethod("set_lumi_dpf_aes_key", "ok");
        await _gateway.SetDeveloperKeyAsync("0123456789abcdef");

        await ((MiHomeLib.XiaomiGateway2.IGateway2Writer)_gateway).WriteAsync("plug-1", "plug", default, ("status", "on"));

        DeveloperKeyRequests().Should().Be(0);
        _messageTransport.Verify(x => x.SendWrite("plug-1", "plug", "0123456789abcdef", It.IsAny<(string, string)[]>()), Times.Once);
    }

    [Theory]
    [InlineData("day-on", "set_rgb", 16909060, 1)]
    [InlineData("day-off", "set_rgb", 0, 0)]
    [InlineData("night-on", "set_night_light_rgb", 16909060, 1)]
    [InlineData("night-off", "set_night_light_rgb", 0, 0)]
    public async Task Light_Commands_Await_And_Send_Packed_Color(string operation, string method, uint rgb, int brightness)
    {
        SendResultMethod(method, "ok");
        switch (operation)
        {
            case "day-on": await _gateway.EnableLightAsync(2, 3, 4, 1); break;
            case "day-off": await _gateway.DisableLightAsync(); break;
            case "night-on": await _gateway.EnableNightLightAsync(2, 3, 4, 1); break;
            case "night-off": await _gateway.DisableNightLightAsync(); break;
        }
        VerifyMethod(method, rgb, brightness);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Sound_Command_Sends_Expected_Sound(bool custom)
    {
        SendResultMethod("play_music_new", "ok");
        if (custom) await _gateway.PlayCustomSoundAsync(10001, 50);
        else await _gateway.PlaySoundAsync(XiaomiGateway2.Sound.Doorbell, 50);
        VerifyMethod("play_music_new", custom ? "10001" : "10", 50);
    }

    [Fact]
    public void Radio_Channel_Equality_Hash_And_Description_Use_All_Values()
    {
        var channel = new XiaomiGateway2.RadioChannel(1234, "http://radio", 0);
        var equal = new XiaomiGateway2.RadioChannel(1234, "http://radio", 0);
        var differentType = new XiaomiGateway2.RadioChannel(1234, "http://radio", 1);
        channel.Equals(null).Should().BeFalse();
        channel.Equals(channel).Should().BeTrue();
        channel.Equals(new object()).Should().BeFalse();
        channel.Equals(equal).Should().BeTrue();
        channel.GetHashCode().Should().Be(equal.GetHashCode());
        channel.Equals(differentType).Should().BeFalse();
        channel.Equals(new XiaomiGateway2.RadioChannel(1235, "http://radio", 0)).Should().BeFalse();
        channel.ToString().Should().Contain("1234").And.Contain("http://radio");
        _gateway.ToString().Should().Contain(XiaomiGateway2.MARKET_MODEL);
    }

    [Fact]
    public async Task Changed_Developer_Key_Is_Used_By_Existing_Plug()
    {
        SetupIdList("plug-test");
        SetupReadAnswers(_gatewaySid, ReadAck(_gatewaySid, "gateway", "{}"), 1);
        SetupReadAnswers("plug-test", ReadAck("plug-test", "plug", "{\"status\":\"off\"}"), 1);
        MiHomeLib.Devices.XiaomiMiSmartPowerPlugCN plug = null;
        _gateway.OnDeviceDiscoveredAsync += d => { plug = (MiHomeLib.Devices.XiaomiMiSmartPowerPlugCN)d; return Task.CompletedTask; };
        await _gateway.DiscoverDevicesAsync();
        SendResultMethod("set_lumi_dpf_aes_key", "ok");
        await _gateway.SetDeveloperKeyAsync("0123456789abcdef");
        await plug.PowerOnAsync();
        _messageTransport.Verify(x => x.SendWrite("plug-test", "plug", "0123456789abcdef", It.IsAny<(string, string)[]>()), Times.Once);
        plug.LastTimeMessageReceived.Should().BeAfter(DateTime.UtcNow.AddMinutes(-1));
    }

    [Fact]
    public async Task SetDeveloperKeyOfWrongLength_Should_Throw_Exceptions()
    {
        // Arrange
        var key = _fixture.Create<string>()[..3]; // key of length 3 charactes

        SendResultMethod("set_lumi_dpf_aes_key", "ok");

        // Act
        var actual = await _gateway.Awaiting(x => x.SetDeveloperKeyAsync(key))
            .Should()
            .ThrowAsync<ArgumentException>()
            .WithMessage("Developer key must be exactly 16 characters long*");

        // Assert
        actual.Which.ParamName.Should().Be("key");
    }

    [Fact]
    public async Task GetDeveloperKey_Returns_CorrectKey()
    {
        // Arrange
        SendResultMethod(string.Empty, ["f40e1b285fes68cd"]);

        // Act
        var key = await _gateway.GetDeveloperKeyAsync();

        // Assert
        VerifyMethod("get_lumi_dpf_aes_key", Array.Empty<string>());
        key.Should().Be("f40e1b285fes68cd");
    }

    [Fact]
    public async Task PlaySound_Should_PlaySound_Successfully()
    {
        // Arrange
        var sound = XiaomiGateway2.Sound.Mimix;
        var volume = 3;

        SendResultMethod("play_music_new", "ok");

        // Act
        await _gateway.PlaySoundAsync(sound, volume);

        // Assert
        VerifyMethod("play_music_new", ((int)sound).ToString(), volume);
    }

    [Fact]
    public async Task Latin_PoliceCar_Sound_Names_Send_The_Expected_Value()
    {
        var messages = new List<string>();
        _miioTransport
            .Setup(transport => transport.SendMessageAsync(It.Is<string>(message =>
                JsonNode.Parse(message)["method"].GetValue<string>() == "play_music_new")))
            .Callback<string>(messages.Add)
            .ReturnsAsync("{\"result\":[\"ok\"],\"id\":1}");

        await _gateway.PlaySoundAsync(XiaomiGateway2.Sound.PoliceCar1, 50);
        await _gateway.PlaySoundAsync((XiaomiGateway2.Sound)0, 50);

        messages.Should().HaveCount(2);
        var namedParameters = JsonNode.Parse(messages[0])["params"].ToJsonString();
        var numericParameters = JsonNode.Parse(messages[1])["params"].ToJsonString();
        namedParameters.Should().Be("[\"0\",50]");
        numericParameters.Should().Be(namedParameters);
    }

    [Fact]
    public void Public_Api_Names_Are_Ascii_Except_Legacy_Cyrillic_Sound_Names()
    {
        var legacyNames = new[] { "Police\u0421ar1", "Police\u0421ar2" };
        var nonAsciiNames = typeof(XiaomiGateway2).Assembly.GetExportedTypes()
            .SelectMany(type => new[] { type.FullName }.Concat(type.GetMembers(
                System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Static |
                System.Reflection.BindingFlags.DeclaredOnly).Select(member => member.Name)))
            .Where(name => name.Any(character => character > 0x7f))
            .Where(name => !legacyNames.Contains(name))
            .ToArray();

        nonAsciiNames.Should().BeEmpty();
    }

    [Fact]
    public async Task SoundsOff_Should_Stop_Playing_Sound()
    {
        // Arrange
        SendResultMethod("play_music_new", "ok");

        // Act
        await _gateway.SoundsOffAsync();

        // Assert
        VerifyMethod("play_music_new", "0", 0);
    }

    [Fact]
    public async Task PlayCustomSound_Should_Play_CustomSound_Successfully()
    {
        // Arrange
        var sound = 10_001;
        var volume = 3;

        SendResultMethod("play_music_new", "ok");

        // Act
        await _gateway.PlayCustomSoundAsync(sound, volume);

        // Assert
        VerifyMethod("play_music_new", sound.ToString(), volume);
    }

    [Theory]
    [InlineData("on", true)]
    [InlineData("off", false)]
    public async Task IsArmingOn_Returns_Arming_State(string reported, bool expected)
    {
        SendResultMethod(string.Empty, [reported]);

        var arming = await _gateway.IsArmingOnAsync();

        VerifyMethod("get_arming", Array.Empty<string>());
        arming.Should().Be(expected);
    }

    [Theory]
    [InlineData(true, "on")]
    [InlineData(false, "off")]
    public async Task SetArming_Sends_Command(bool on, string expected)
    {
        SendResultMethod(string.Empty, ["ok"]);

        if (on) await _gateway.SetArmingOnAsync();
        else await _gateway.SetArmingOffAsync();

        VerifyMethod("set_arming", [expected]);
    }

    [Theory]
    [MemberData(nameof(IntGetters))]
    public async Task Arming_Getter_Returns_Integer(string property, int value, Func<XiaomiGateway2, Task<int>> get, object[] expectedRequest)
    {
        SendResultMethod(string.Empty, [value]);

        var actual = await get(_gateway);

        VerifyMethod((string)expectedRequest[0], (object[])expectedRequest[1]);
        actual.Should().Be(value, property);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(30)]
    public async Task SetArmingWaitTime_Sends_Command(int seconds)
    {
        SendResultMethod(string.Empty, ["ok"]);

        await _gateway.SetArmingWaitTimeAsync(seconds);

        VerifyMethod("set_arm_wait_time", [seconds]);
    }

    [Theory]
    [InlineData(40)]
    [InlineData(45)]
    public async Task SetArmingOffTime_Sends_Command(int seconds)
    {
        SendResultMethod(string.Empty, ["ok"]);

        await _gateway.SetArmingOffTimeAsync(seconds);

        VerifySetDeviceProp(new { sid = "lumi.0", alarm_time_len = seconds });
    }

    [Theory]
    [InlineData(40)]
    [InlineData(45)]
    public async Task SetArmingBlinkingTime_Sends_Command(int seconds)
    {
        SendResultMethod(string.Empty, ["ok"]);

        await _gateway.SetArmingBlinkingTimeAsync(seconds);

        VerifySetDeviceProp(new { sid = "lumi.0", en_alarm_light = seconds });
    }

    [Theory]
    [InlineData(15)]
    [InlineData(30)]
    public async Task SetArmingVolume_Sends_Command(int volume)
    {
        SendResultMethod(string.Empty, ["ok"]);

        await _gateway.SetArmingVolumeAsync(volume);

        VerifyMethod("set_alarming_volume", [volume]);
    }

    [Fact]
    public async Task GetRadioChannels_Returns_List_of_RadioChannels()
    {
        SetupRadioChannels(DefaultChannels);

        var radioChannels = await _gateway.GetRadioChannelsAsync();

        _miioTransport.Verify(x => x.SendMessageAsync(new { id = 1, method = "get_channels", @params = new { start = 0 } }.ToJson()), Times.Once());
        radioChannels.Should().HaveCount(3);
    }

    [Fact]
    public async Task AddRadioChannel_with_Id_less_than_1024_throws_exception()
    {
        await _gateway.Awaiting(x => x.AddRadioChannelAsync(1000, "url here")).Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task AddRadioChannel_with_existing_Id_throws_exception()
    {
        SetupRadioChannels(1025, 1045, 1027);

        await _gateway.Awaiting(x => x.AddRadioChannelAsync(1045, "http://192.168.1.1/radio.m3u8")).Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task AddRadioChannel_Sends_Command()
    {
        const string url = "http://192.168.1.1/radio4.m3u8";
        SetupRadioChannels(DefaultChannels);
        SendResultMethod("add_channels", ["ok"]);

        await _gateway.AddRadioChannelAsync(1045, url);

        VerifySentSecond("add_channels", new { chs = new[] { Channel(1045, url) } });
    }

    [Fact]
    public async Task RemoveRadioChannel_Should_Throw_Exception_When_Non_Existing_Id()
    {
        SetupRadioChannels(DefaultChannels);

        await _gateway.Awaiting(x => x.RemoveRadioChannelAsync(1045)).Should().ThrowAsync<ArgumentException>();
    }

    [Theory]
    [InlineData(1027)]
    [InlineData(1025)]
    public async Task RemoveRadioChannel_Sends_Command(int channelId)
    {
        SetupRadioChannels(DefaultChannels);
        SendResultMethod("remove_channels", ["ok"]);

        await _gateway.RemoveRadioChannelAsync(channelId);

        VerifySentSecond("remove_channels", new { chs = new[] { Channel(channelId) } });
    }

    [Fact]
    public async Task RemoveAllRadioChannels_Sends_Command()
    {
        SetupRadioChannels(DefaultChannels);
        SendResultMethod("remove_channels", ["ok"]);

        await _gateway.RemoveAllRadioChannelsAsync();

        VerifySentSecond("remove_channels", new { chs = new[] { Channel(1025), Channel(1026), Channel(1027) } });
    }

    [Fact]
    public async Task PlayRadio_Should_Throw_Exception_When_Wrong_Volume()
    {
        await _gateway.Awaiting(x => x.PlayRadioAsync(1045, 120)).Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task PlayRadio_Should_Throw_Exception_When_Wrong_ChannelId()
    {
        SetupRadioChannels(DefaultChannels);

        await _gateway.Awaiting(x => x.PlayRadioAsync(1045, 50)).Should().ThrowAsync<ArgumentException>();
    }

    [Theory]
    [InlineData(1027)]
    [InlineData(1025)]
    public async Task PlayRadio_Sends_Command(int channelId)
    {
        SetupRadioChannels(DefaultChannels);
        SendResultMethod("play_specify_fm", ["ok"]);

        await _gateway.PlayRadioAsync(channelId, 50);

        VerifySentSecond("play_specify_fm", new[] { channelId, 50 });
    }

    [Fact]
    public async Task StopRadio_Sends_Command()
    {
        SendResultMethod("play_fm", ["ok"]);

        await _gateway.StopRadioAsync();

        VerifyMethod("play_fm", ["off"]);
    }

    [Fact]
    public async Task Rejected_Write_Key_Is_Requested_Again_Only_For_Key_Errors()
    {
        StartDiscovery();
        var writer = (IGateway2Writer)_gateway;
        await writer.WriteAsync("plug-1", "plug", default, ("status", "on"));
        Assert.Equal(1, DeveloperKeyRequests());

        RaiseMessage(CreateCommand("write_ack", "plug", "plug-1", 1, new() { ["error"] = "Invalid key" }));
        RaiseGatewayMessage("report", _gatewaySid, "{\"rgb\":101}");
        await WaitForMessageAsync(() => _gateway.Rgb == 101);
        await writer.WriteAsync("plug-1", "plug", default, ("status", "off"));
        Assert.Equal(2, DeveloperKeyRequests());

        RaiseMessage(CreateCommand("write_ack", "plug", "plug-1", 1, new() { ["error"] = "Unknown device" }));
        RaiseGatewayMessage("report", _gatewaySid, "{\"rgb\":102}");
        await WaitForMessageAsync(() => _gateway.Rgb == 102);
        await writer.WriteAsync("plug-1", "plug", default, ("status", "on"));
        Assert.Equal(2, DeveloperKeyRequests());
        Assert.Single(_loggerFactory.Entries, x => x.Level == Microsoft.Extensions.Logging.LogLevel.Warning &&
            x.Message.Contains("rejected the write key"));
    }


    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PowerOn_During_Or_After_Dispose_Throws_ObjectDisposedException(bool afterDispose)
    {
        var miio = new Mock<IMiioTransport>();
        var requests = miio.As<IMiioRequests>();
        var pending = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var keyRequested = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        requests.Setup(x => x.RequestAsync("get_lumi_dpf_aes_key", It.IsAny<object>(), It.IsAny<MiioRetryPolicy>(), It.IsAny<CancellationToken>()))
            .Returns((string method, object parameters, MiioRetryPolicy policy, CancellationToken token) =>
            {
                keyRequested.TrySetResult(true);
                return pending.Task.WaitAsync(token);
            });
        var gateway = new XiaomiGateway2(miio.Object, _messageTransport.Object, _gatewaySid, _loggerFactory);
        try
        {
            SetupIdList("plug");
            SetupReadAnswers(_gatewaySid, ReadAck(_gatewaySid, "gateway", "{}"), 1);
            SetupReadAnswers("plug", ReadAck("plug", "plug", "{\"status\":\"off\"}"), 1);
            await gateway.DiscoverDevicesAsync();
            var plug = gateway.GetDeviceById<MiHomeLib.Devices.XiaomiMiSmartPowerPlugCN>("plug");
            IGateway2Writer writer = gateway;

            Task command;
            if (afterDispose)
            {
                gateway.Dispose();
                command = writer.WriteAsync("plug", "plug", default, ("status", "on"));
            }
            else
            {
                command = plug.PowerOnAsync();
                await keyRequested.Task.WaitAsync(TimeSpan.FromSeconds(1));
                gateway.Dispose();
            }

            var error = await Assert.ThrowsAsync<ObjectDisposedException>(() => command.WaitAsync(TimeSpan.FromSeconds(1)));
            Assert.Equal(nameof(XiaomiGateway2), error.ObjectName);
            _messageTransport.Verify(x => x.SendWrite("plug", "plug", It.IsAny<string>(), It.IsAny<(string, string)[]>()), Times.Never);
        }
        finally { await gateway.DisposeAsync(); }
    }

    [Fact]
    public async Task PowerOn_Cancels_While_Waiting_For_Developer_Key()
    {
        var miio = new Mock<IMiioTransport>();
        var requests = miio.As<IMiioRequests>();
        var pending = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        requests.Setup(x => x.RequestAsync("get_lumi_dpf_aes_key", It.IsAny<object>(), It.IsAny<MiioRetryPolicy>()))
            .Returns(pending.Task);
        requests.Setup(x => x.RequestAsync("get_lumi_dpf_aes_key", It.IsAny<object>(), It.IsAny<MiioRetryPolicy>(), It.IsAny<CancellationToken>()))
            .Returns((string method, object parameters, MiioRetryPolicy policy, CancellationToken token) => pending.Task.WaitAsync(token));
        await using var gateway = new XiaomiGateway2(miio.Object, _messageTransport.Object, _gatewaySid, _loggerFactory);
        SetupIdList("plug");
        SetupReadAnswers(_gatewaySid, ReadAck(_gatewaySid, "gateway", "{}"), 1);
        SetupReadAnswers("plug", ReadAck("plug", "plug", "{\"status\":\"off\"}"), 1);
        await gateway.DiscoverDevicesAsync();
        var plug = gateway.GetDeviceById<MiHomeLib.Devices.XiaomiMiSmartPowerPlugCN>("plug");

        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            plug.PowerOnAsync(cancel.Token).WaitAsync(TimeSpan.FromSeconds(1)));
        _messageTransport.Verify(x => x.SendWrite("plug", "plug", It.IsAny<string>(), It.IsAny<(string, string)[]>()), Times.Never);
    }

}
