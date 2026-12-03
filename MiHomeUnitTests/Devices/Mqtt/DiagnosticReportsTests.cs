using MiHomeUnitTests.Protocols;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using FluentAssertions;
using MiHomeLib.Devices;
using MiHomeLib.Helpers;
using MiHomeLib.Protocols;
using Xunit;

namespace MiHomeUnitTests.Devices.Mqtt;

public class DiagnosticReportsTests : ProtocolDeviceTestBase
{
    public static IEnumerable<object[]> Cases()
    {
        var diagnostics = new[] { "Voltage", "BatteryPercent", "LinkQuality", "ChipTemperature" };
        foreach (var row in SupportedDevicesTests.Expected.Where(row => row.Protocol == DeviceProtocol.LumiMqtt))
            foreach (var name in diagnostics)
                if (row.Type.GetProperty(name) is not null && row.Type.GetEvent("On" + name + "ChangeAsync") is not null)
                    yield return new object[] { row.Model, name };
    }

    public static IEnumerable<object[]> Models() => SupportedDevicesTests.Expected
        .Where(row => row.Protocol == DeviceProtocol.LumiMqtt).Select(row => new object[] { row.Model });

    [Theory]
    [MemberData(nameof(Models))]
    public void Description_Identifies_Model_And_Device(string model)
    {
        ProtocolDeviceRegistry.TryCreate(DeviceProtocol.LumiMqtt, model, "diagnostic-device", 42, _loggerFactory, out var device).Should().BeTrue();
        using var lifetime = device;
        ((ProtocolMappedDeviceBase)device).Model.Should().Be(model);
        device.ToString().Should().Contain("diagnostic-device").And.Contain(model);
        var shortId = device.GetType().GetProperty("ShortId");
        shortId.Should().NotBeNull();
        shortId.GetValue(device).Should().Be(42);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Diagnostic_Report_Updates_Property_And_Passes_Previous_Value_Even_When_Repeated(string model, string name)
    {
        ProtocolDeviceRegistry.TryCreate(DeviceProtocol.LumiMqtt, model, "test", 0, _loggerFactory, out var device).Should().BeTrue();
        using var lifetime = device;
        var resource = name == "Voltage" && model == AqaraDualWirelessRelayCN.LUMI_MQTT_MODEL ? "0.11.85" : name switch { "Voltage" => "8.0.2008", "BatteryPercent" => "8.0.2001", "LinkQuality" => "8.0.2007", _ => "8.0.2006" };
        var firstRaw = name == "Voltage" ? 3015 : 70;
        var secondRaw = name == "Voltage" ? 2980 : 65;
        var first = name == "Voltage" ? firstRaw / 1000f : firstRaw;
        var second = name == "Voltage" ? secondRaw / 1000f : secondRaw;
        string Report(int value) => model == AqaraWirelessMiniSwitchCN2.LUMI_MQTT_MODEL
            ? $"[{{\"siid\":3,\"piid\":2,\"value\":{value}}}]"
            : $"[{{\"res_name\":\"{resource}\",\"value\":{value}}}]";
        device.ParseData(Report(firstRaw));
        var property = device.GetType().GetProperty(name);
        var changes = new List<(double Previous, double Current, DateTime TimestampUtc)>();
        var evt = device.GetType().GetEvent("On" + name + "ChangeAsync");
        evt.Should().NotBeNull();
        var valueType = name == "Voltage" ? typeof(float) : typeof(byte);
        evt!.AddEventHandler(device, CreateChangeRecorder(valueType, changes, () => property!.GetValue(device)));
        var firstReceivedAt = new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc);
        var secondReceivedAt = firstReceivedAt.AddSeconds(1);

        MessageReception.Run(firstReceivedAt, () => device.ParseData(Report(secondRaw)));
        MessageReception.Run(secondReceivedAt, () => device.ParseData(Report(secondRaw)));

        changes.Should().HaveCount(2);
        changes[0].Previous.Should().BeApproximately(first, 0.00001);
        changes[0].Current.Should().BeApproximately(second, 0.00001);
        changes[0].TimestampUtc.Should().Be(firstReceivedAt);
        changes[1].Previous.Should().BeApproximately(second, 0.00001);
        changes[1].Current.Should().BeApproximately(second, 0.00001);
        changes[1].TimestampUtc.Should().Be(secondReceivedAt);
        Convert.ToSingle(property!.GetValue(device)).Should().BeApproximately(second, 0.00001f);
        ((ProtocolMappedDeviceBase)device).Model.Should().Be(model);
        device.ToString().Should().Contain(model);
        _loggerFactory.Entries.Should().NotContain(x => x.Level >= Microsoft.Extensions.Logging.LogLevel.Warning);
    }

    private static Delegate CreateChangeRecorder(
        Type valueType, List<(double Previous, double Current, DateTime TimestampUtc)> changes, Func<object> readProperty) =>
        (Delegate)typeof(DiagnosticReportsTests)
            .GetMethod(nameof(CreateChangeRecorderGeneric), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(valueType)
            .Invoke(null, [changes, readProperty])!;

    private static Delegate CreateChangeRecorderGeneric<T>(
        List<(double Previous, double Current, DateTime TimestampUtc)> changes, Func<object> readProperty) =>
        new Func<ValueChange<T>, Task>(change =>
        {
            changes.Add((Convert.ToDouble(change.Previous), Convert.ToDouble(change.Current), change.TimestampUtc));
            Convert.ToSingle(readProperty()).Should().BeApproximately(Convert.ToSingle(change.Current), 0.00001f);
            return Task.CompletedTask;
        });
}
