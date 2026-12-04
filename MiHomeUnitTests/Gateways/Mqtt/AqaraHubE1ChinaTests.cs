using System.Threading;
using MiHomeUnitTests.Devices.Mqtt;
using Xunit;
using FluentAssertions;
using MiHomeLib.MqttGateway;
using System;
using AutoFixture;
using Moq;
using System.Threading.Tasks;

namespace MiHomeUnitTests.Gateways.Mqtt;

public class AqaraHubE1ChinaTests : MqttDeviceTestBase
{
    private const string GW_DID = "1111111111";
    private readonly AqaraHubE1China _gw;

    public AqaraHubE1ChinaTests()
    {
        _gw = new AqaraHubE1China(GW_DID, _miioTransport.Object, _mqttTransport.Object, _devicesDiscoverer.Object, _loggerFactory);

        // 4.0 defers the miIO.info request: the constructor no longer performs it.
        // The tests were written for 3.x, where that request took id 1, so ask for the information explicitly.
        _gw.GetInfoAsync().GetAwaiter().GetResult();
    }

    [Fact]
    public async Task Dispose_Unsubscribes_And_Disposes_Both_Transports()
    {
        _devicesDiscoverer.Setup(x => x.DiscoverZigBeeDevicesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        await _gw.DiscoverDevicesAsync();
        _gw.Dispose();
        _mqttTransport.VerifyRemove(x => x.OnMessageReceived -= It.IsAny<Action<string, string>>(), Times.Once);
        _mqttTransport.Verify(x => x.Dispose(), Times.Once);
        _miioTransport.Verify(x => x.Dispose(), Times.Once);
    }

    [Fact]
    public async Task Get_LedEnabled_Should_Return_Correct_Value()
    {
        // Arrange
        SetupGetProperties((6, 1, GW_DID, 1));

        // Act
        var ledEnabled = await _gw.GetNightModeEnabledAsync();

        // Assert
        VerifyGetProperties(6, 1, GW_DID);
        ledEnabled.Should().BeTrue();
    }

    [Fact]
    public async Task Set_LedEnabled_Should_Work_As_Expected()
    {
        // Arrange
        var expected = 0;
        SetupSetProperties();

        // Act
        await _gw.SetNightModeEnabledAsync(false);

        // Assert
        VerifySetProperties(6, 1, GW_DID, expected, 2);
    }

    [Fact]
    public async Task Get_NightModeEffectiveTime_Returns_Correct_DoNotDisturbEffectiveTime()
    {
        // Arrange
        var (expectedStartHour, exectedStartMinute, expectedEndHour, expectedEndMinute) = ((byte)23, (byte)05, (byte)08, (byte)10);
        var str = $"{expectedStartHour:D2}:{exectedStartMinute:D2}-{expectedEndHour:D2}:{expectedEndMinute:D2}";

        SetupGetProperties((6, 2, GW_DID, str));

        // Act
        var (startHour, startMinute, endHour, endMinute) = await _gw.GetNightModeEffectiveHoursAsync();

        // Assert
        VerifyGetProperties(6, 2, GW_DID);
        startHour.Should().Be(expectedStartHour);
        startMinute.Should().Be(exectedStartMinute);
        endHour.Should().Be(expectedEndHour);
        endMinute.Should().Be(expectedEndMinute);
    }

    [Fact]
    public async Task Set_Correct_NightMode_EffectiveTime_Should_Work_As_Expected()
    {
        // Arrange
        var (expectedStartHour, exectedStartMinute, expectedEndHour, expectedEndMinute) = ((byte)23, (byte)05, (byte)08, (byte)10);
        var expected = $"{expectedStartHour:D2}:{exectedStartMinute:D2}-{expectedEndHour:D2}:{expectedEndMinute:D2}"; ;
        SetupSetProperties();

        // Act
        await _gw.SetNightModeEffectiveHoursAsync((expectedStartHour, exectedStartMinute, expectedEndHour, expectedEndMinute));

        // Assert
        VerifySetProperties(6, 2, GW_DID, expected, 2);
    }

    [Theory]
    [InlineData(25, 05, 08, 10)]
    [InlineData(23, 60, 08, 10)]
    [InlineData(23, 05, 30, 10)]
    [InlineData(23, 05, 08, 65)]
    public async Task Set_InCorrect_EffectiveTime_Should_Throw_Exception(byte startHour, byte startMinute, byte endHour, byte endMinute)
    {
        // Act
        await _gw
            .Awaiting(x => x.SetNightModeEffectiveHoursAsync((startHour, startMinute, endHour, endMinute)))
            .Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task Get_HotspotModeEnabled_Should_Return_Correct_Value()
    {
        // Arrange
        SetupGetProperties((19, 1, GW_DID, true));

        // Act
        var hotspotEnabled = await _gw.GetHotspotModeEnabledAsync();

        // Assert
        VerifyGetProperties(19, 1, GW_DID);
        hotspotEnabled.Should().BeTrue();
    }

    [Fact]
    public async Task Set_HotspotModeEnabled_Should_Work_As_Expected()
    {
        // Arrange
        var expected = false;
        SetupSetProperties();

        // Act
        await _gw.SetHotspotModeEnabledAsync(false);

        // Assert
        VerifySetProperties(19, 1, GW_DID, expected, 2);
    }

    [Fact]
    public async Task Get_HotspotName_Should_Return_Correct_Value()
    {
        // Arrange
        string expected = "hotspotname";

        SetupGetProperties((19, 2, GW_DID, expected));

        // Act
        var hotspotName = await _gw.GetHotspotNameAsync();

        // Assert
        VerifyGetProperties(19, 2, GW_DID);
        hotspotName.Should().Be(expected);
    }

    [Fact]
    public async Task Set_Correct_HotspotName_Should_Work_As_Expected()
    {
        // Arrange
        var expected = _fixture.Create<string>()[..10];
        SetupSetProperties();

        // Act
        await _gw.SetHotspotNameAsync(expected);

        // Assert
        VerifySetProperties(19, 2, GW_DID, expected, 2);
    }

    [Fact]
    public async Task Set_Incorrect_HotspotName_Should_Throw_Exception()
    {
        // Arrange
        var expected = _fixture.Create<string>()[..36]; // not valid length
        SetupSetProperties();

        // Act & Assert
        await _gw
            .Awaiting(x => x.SetHotspotNameAsync(expected))
            .Should()
            .ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task Get_HotspotPassword_Should_Return_Correct_Value()
    {
        // Arrange
        string expected = _fixture.Create<string>();

        SetupGetProperties((19, 3, GW_DID, expected));

        // Act
        var hotspotPassword = await _gw.GetHotspotPasswordAsync();

        // Assert
        VerifyGetProperties(19, 3, GW_DID);
        hotspotPassword.Should().Be(expected);
    }

    [Fact]
    public async Task Set_Correct_HotspotPassword_Should_Work_As_Expected()
    {
        // Arrange
        var expected = _fixture.Create<string>();
        SetupSetProperties();

        // Act
        await _gw.SetHotspotPasswordAsync(expected);

        // Assert
        VerifySetProperties(19, 3, GW_DID, expected, 2);
    }

    [Fact]
    public async Task Set_Incorrect_HotspotPassword_Should_Throw_Exception()
    {
        // Arrange
        var expected = string.Join(string.Empty, _fixture.Create<string>(), _fixture.Create<string>());

        SetupSetProperties();

        // Act & Assert
        await _gw
            .Awaiting(x => x.SetHotspotPasswordAsync(expected))
            .Should()
            .ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task Get_HotspotClients_Should_Return_Correct_Value()
    {
        // Arrange
        var expected = "[{'ip':'192.168.189.8','mac':'58:85:a2:00:e4:9b','name':'client1'},{'ip':'192.168.189.7','mac':'58:85:a2:00:e4:9a','name':'client2'}]";

        SetupGetProperties((19, 4, GW_DID, expected));

        // Act
        var hotspotClients = await _gw.GetHotspotClientsAsync();

        // Assert
        VerifyGetProperties(19, 4, GW_DID);
        hotspotClients[0].name.Should().Be("client1");
        hotspotClients[1].name.Should().Be("client2");
    }

    [Theory]
    [InlineData("[{\"ip\":\"1\",\"mac\":\"m\",\"name\":\"Sergey's phone\"}]", "Sergey's phone")]
    [InlineData("[{'ip':'1','mac':'m','name':'Sergey\\'s phone'}]", "Sergey's phone")]
    [InlineData("[{'ip':'1','mac':'m','name':'Телефон \"дом\"'}]", "Телефон \"дом\"")]
    public async Task Client_Names_Preserve_Quotes_And_Unicode(string json, string expected)
    {
        SetupGetProperties((19, 4, GW_DID, json));
        (await _gw.GetHotspotClientsAsync()).Should().ContainSingle().Which.name.Should().Be(expected);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 32)]
    [InlineData(true, 0)]
    [InlineData(true, 50)]
    public async Task String_Boundaries_Are_Sent_Unmodified(bool password, int length)
    {
        var value = new string('я', length);
        SetupSetProperties();
        if (password) await _gw.SetHotspotPasswordAsync(value);
        else await _gw.SetHotspotNameAsync(value);
        VerifySetProperties(19, password ? 3 : 2, GW_DID, value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Null_String_Is_Rejected_Without_Request(bool password)
    {
        Func<Task> set = () => password ? _gw.SetHotspotPasswordAsync(null) : _gw.SetHotspotNameAsync(null);
        await set.Should().ThrowAsync<ArgumentNullException>();
        _miioTransport.Verify(x => x.SendMessageAsync(It.Is<string>(v => v.Contains("set_properties"))), Times.Never);
    }

    [Theory]
    [InlineData("{\"result\":[{\"did\":\"1111111111\",\"code\":-4003}]}")]
    [InlineData("{\"result\":[]}")]
    [InlineData("{\"result\":[{\"did\":\"1111111111\",\"code\":0}]}")]
    [InlineData("{\"result\":[{\"did\":\"1111111111\",\"code\":\"bad\",\"value\":1}]}")]
    [InlineData("{\"result\":[{\"did\":\"1111111111\",\"code\":0,\"value\":null}]}")]
    [InlineData("{\"result\":[{\"did\":\"1111111111\",\"code\":0,\"value\":1},{\"did\":\"1111111111\",\"code\":0,\"value\":2}]}")]
    [InlineData("{\"error\":{\"code\":-1,\"message\":\"failed\"}}")]
    public async Task Invalid_Miot_Response_Gives_Operation_Error(string response)
    {
        _miioTransport.Setup(x => x.SendMessageAsync(It.Is<string>(v => v.Contains("get_properties")))).ReturnsAsync(response);
        Func<Task> read = () => _gw.GetHotspotNameAsync();
        await read.Should().ThrowAsync<InvalidOperationException>().WithMessage("*19/2*");
    }

    [Fact]
    public async Task Discovery_Only_Reads_Zigbee()
    {
        _devicesDiscoverer.Setup(x => x.DiscoverZigBeeDevicesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        await _gw.DiscoverDevicesAsync();
        _devicesDiscoverer.Verify(x => x.DiscoverZigBeeDevicesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _devicesDiscoverer.Verify(x => x.DiscoverBleDevicesAsync(It.IsAny<CancellationToken>()), Times.Never);
        _devicesDiscoverer.Verify(x => x.DiscoverMeshDevicesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
