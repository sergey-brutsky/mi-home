using MiHomeUnitTests.Infrastructure;
using System.Threading.Tasks;
using FluentAssertions;
using MiHomeLib.MiioDevices;
using Xunit;
using static MiHomeLib.MiioDevices.XiaomiAirHumidifierV1;

namespace MiHomeUnitTests.Devices.Miio;

public class XiaomiAirHumidifierV1Tests: MiioDeviceTestBase
{
    [Theory]
    [InlineData("0", "0.0")]
    [InlineData("5", "0.5")]
    [InlineData("95", "9.5")]
    [InlineData("100", "10.0")]
    [InlineData("-5", "-0.5")]
    [InlineData("-95", "-9.5")]
    [InlineData("1000", "100.0")]
    public async Task Status_Parses_Temperature_Independently_Of_Culture(string raw, string expected)
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("ru-RU");
            SendResultMethod("get_prop", "on", "high", raw, "45", "0", "on", "off", "50");
            var status = await _airHumidifier.GetStatusAsync();
            status.Temperature.Should().Be(float.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = previous; }
    }

    private readonly XiaomiAirHumidifierV1 _airHumidifier;

    public XiaomiAirHumidifierV1Tests()
    {
        _airHumidifier = new XiaomiAirHumidifierV1(_miioTransport.Object);
    }

    [Fact]
    public async Task Disabled_Buzzer_And_ChildLock_Send_Off()
    {
        SendResultMethod("set_buzzer", "ok");
        SendResultMethod("set_child_lock", "ok");
        await _airHumidifier.SetBuzzerEnabledAsync(false);
        await _airHumidifier.SetChildLockEnabledAsync(false);
        VerifyMethod("set_buzzer", "off");
        VerifyMethodWithId("set_child_lock", 2, "off");
    }

    [Fact]
    public async Task TurnOn_Sends_Command()
    {
        SendResultMethod("set_power", "ok");

        await _airHumidifier.TurnOnAsync();

        VerifyMethod("set_power", "on");
    }

    [Fact]
    public async Task TurnOff_Sends_Command()
    {
        SendResultMethod("set_power", "ok");

        await _airHumidifier.TurnOffAsync();

        VerifyMethod("set_power", "off");
    }

    [Theory]
    [InlineData(Mode.High, "high")]
    [InlineData(Mode.Medium, "medium")]
    public async Task SetMode_Sends_Command(Mode mode, string expected)
    {
        SendResultMethod("set_mode", "ok");

        await _airHumidifier.SetModeAsync(mode);

        VerifyMethod("set_mode", expected);
    }

    [Fact]
    public async Task GetPowerState_Returns_Power_State()
    {
        SendResultMethod("get_prop", "on");

        var power = await _airHumidifier.GetPowerStateAsync();

        VerifyMethod("get_prop", "power");
        power.Should().BeTrue();
    }

    [Theory]
    [InlineData("high", Mode.High)]
    [InlineData("medium", Mode.Medium)]
    public async Task GetMode_Returns_Mode(string reported, Mode expected)
    {
        SendResultMethod("get_prop", reported);

        var mode = await _airHumidifier.GetModeAsync();

        VerifyMethod("get_prop", "mode");
        mode.Should().Be(expected);
    }

    [Theory]
    [InlineData("323", 32.3f)]
    [InlineData("325", 32.5f)]
    public async Task GetTemperature_Returns_Temperature(string reported, float expected)
    {
        SendResultMethod("get_prop", reported);

        var temperature = await _airHumidifier.GetTemperatureAsync();

        VerifyMethod("get_prop", "temp_dec");
        temperature.Should().Be(expected);
    }

    [Theory]
    [InlineData("45", 45)]
    [InlineData("41", 41)]
    public async Task GetHumidity_Returns_Humidity(string reported, int expected)
    {
        SendResultMethod("get_prop", reported);

        var humidity = await _airHumidifier.GetHumidityAsync();

        VerifyMethod("get_prop", "humidity");
        humidity.Should().Be(expected);
    }

    [Theory]
    [InlineData("0", Brightness.Bright)]
    [InlineData("2", Brightness.Off)]
    public async Task GetBrightness_Returns_Brightness(string reported, Brightness expected)
    {
        SendResultMethod("get_prop", reported);

        var brightness = await _airHumidifier.GetBrightnessAsync();

        VerifyMethod("get_prop", "led_b");
        brightness.Should().Be(expected);
    }

    [Theory]
    [InlineData(Brightness.Bright, 0)]
    [InlineData(Brightness.Off, 2)]
    public async Task SetBrightness_Sends_Command(Brightness brightness, int expected)
    {
        SendResultMethod("set_led_b", "ok");

        await _airHumidifier.SetBrightnessAsync(brightness);

        VerifyMethod("set_led_b", expected);
    }

    [Fact]
    public async Task GetTargetHumidity_Returns_TargetHumidity()
    {
        SendResultMethod("get_prop", "50");

        var targetHumidity = await _airHumidifier.GetTargetHumidityAsync();

        VerifyMethod("get_prop", "limit_hum");
        targetHumidity.Should().Be(50);
    }

    [Theory]
    [InlineData("on", true)]
    [InlineData("off", false)]
    public async Task GetBuzzerEnabled_Returns_Buzzer_State(string reported, bool expected)
    {
        SendResultMethod("get_prop", reported);

        var buzzer = await _airHumidifier.GetBuzzerEnabledAsync();

        VerifyMethod("get_prop", "buzzer");
        buzzer.Should().Be(expected);
    }

    [Fact]
    public async Task Enabled_Buzzer_Sends_Command()
    {
        SendResultMethod("set_buzzer", "ok");

        await _airHumidifier.SetBuzzerEnabledAsync(true);

        VerifyMethod("set_buzzer", "on");
    }

    [Theory]
    [InlineData("on", true)]
    [InlineData("off", false)]
    public async Task GetChildLockEnabled_Returns_ChildLock_State(string reported, bool expected)
    {
        SendResultMethod("get_prop", reported);

        var childLock = await _airHumidifier.GetChildLockEnabledAsync();

        VerifyMethod("get_prop", "child_lock");
        childLock.Should().Be(expected);
    }

    [Fact]
    public async Task Enabled_ChildLock_Sends_Command()
    {
        SendResultMethod("set_child_lock", "ok");

        await _airHumidifier.SetChildLockEnabledAsync(true);

        VerifyMethod("set_child_lock", "on");
    }

    [Fact]
    public void ToString_Describes_The_Device_Without_A_Request()
    {
        var description = _airHumidifier.ToString();

        description.Should().Be($"Model: CJJSQ01ZM zhimi.humidifier.v1, Ip: {_miioTransport.Object.Ip}");
        _miioTransport.Verify(transport => transport.SendMessageAsync(Moq.It.IsAny<string>()), Moq.Times.Never);
    }
}
