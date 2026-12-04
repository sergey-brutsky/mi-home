using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using MiHomeLib.Devices;
using MiHomeLib.Protocols;
using Moq;
using Xunit;

namespace MiHomeUnitTests.Devices.Mqtt;

public class SensitivityAsyncApiTests : MqttDeviceTestBase
{
    [Fact]
    public async Task Smoke_Sensitivity_Sends_The_Expected_Command()
    {
        using var sensor = CreateLumiProtocolDevice<XiaomiHoneywellSmokeDetector>(XiaomiHoneywellSmokeDetector.LUMI_MQTT_MODEL);
        ((IProtocolMappedManageableDevice)sensor).SetMqttTransport(_mqttTransport.Object);
        await sensor.SetSensitivityAsync(XiaomiHoneywellSmokeDetector.SensitivityMode.LowSmoke);
        _mqttTransport.Verify(x => x.SendMessageAsync("{\"cmd\":\"write\",\"did\":\"" + sensor.DeviceId + "\",\"params\":[{\"res_name\":\"14.1.85\",\"value\":67239936}]}", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Vibration_Sensitivity_Sends_The_Expected_Command()
    {
        using var sensor = CreateLumiProtocolDevice<AqaraVibrationSensor>(AqaraVibrationSensor.LUMI_MQTT_MODEL);
        ((IProtocolMappedManageableDevice)sensor).SetMqttTransport(_mqttTransport.Object);
        await sensor.SetSensitivityAsync(AqaraVibrationSensor.SensitivityState.Low);
        _mqttTransport.Verify(x => x.SendMessageAsync("{\"cmd\":\"write\",\"did\":\"" + sensor.DeviceId + "\",\"params\":[{\"res_name\":\"14.1.85\",\"value\":21}]}", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Smoke_Raises_And_Awaits_Sensitivity_Event()
    {
        using var sensor = CreateLumiProtocolDevice<XiaomiHoneywellSmokeDetector>(XiaomiHoneywellSmokeDetector.LUMI_MQTT_MODEL);
        var complete = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        sensor.OnSmokeSensitivityModeChangedAsync += value =>
        {
            value.Should().Be(XiaomiHoneywellSmokeDetector.SensitivityMode.LowSmoke);
            complete.TrySetResult(true);
            return Task.CompletedTask;
        };
        sensor.ParseData("[{\"res_name\":\"14.1.85\",\"value\":67239936}]");
        await complete.Task.WaitAsync(System.TimeSpan.FromSeconds(2));
    }

    [Theory]
    [InlineData(AqaraOppleTwoButtonsWirelessSwitch.LUMI_MQTT_MODEL)]
    [InlineData(AqaraOppleFourButtonsWirelessSwitch.LUMI_MQTT_MODEL)]
    public void Registry_Opple_Devices_Use_The_Correct_Base_Type(string model)
    {
        ProtocolDeviceRegistry.TryCreate(DeviceProtocol.LumiMqtt, model, "test", 0, NullLoggerFactory.Instance, out var device).Should().BeTrue();
        using (device)
        {
            if (model == AqaraOppleTwoButtonsWirelessSwitch.LUMI_MQTT_MODEL)
            {
                device.Should().BeOfType<AqaraOppleTwoButtonsWirelessSwitch>();
                device.Should().BeAssignableTo<AqaraOppleWirelessSwitch>();
            }
            else
            {
                device.Should().BeOfType<AqaraOppleFourButtonsWirelessSwitch>();
                device.Should().BeAssignableTo<AqaraOppleWirelessSwitch>();
            }
        }
    }
}
