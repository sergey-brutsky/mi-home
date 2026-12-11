using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using MiHomeLib.Devices;
using MiHomeLib.MiioDevices;
using MiHomeLib.Protocols;
using Xunit;

namespace MiHomeUnitTests.Protocols;

public sealed class ReadmeSupportedDevicesTests
{
    private const BindingFlags PublicStatic = BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy;

    [Fact]
    public void Zigbee_Ble_Table_Matches_Protocol_Registrations()
    {
        var rows = ReadTableRows("## Supported zigbee/ble devices",
            row => row.StartsWith("| [", StringComparison.Ordinal));
        var deviceTypes = SupportedDevicesTests.Expected.Select(entry => entry.Type).Distinct().ToArray();

        foreach (var deviceType in deviceTypes)
        {
            var marketModel = GetConstant(deviceType, "MARKET_MODEL");
            var matches = rows.Where(row => ContainsMarketModel(row, marketModel)).ToArray();
            Assert.True(matches.Length == 1,
                $"{deviceType.Name} ({marketModel}) must have exactly one README row; found {matches.Length}.");

            var readmeColumns = matches[0].Split('|').Skip(2).Select(cell => cell.Trim()).ToArray();
            var registrations = SupportedDevicesTests.Expected.Where(entry => entry.Type == deviceType).ToArray();
            var expectedColumns = new[]
            {
                HasProtocol(registrations, DeviceProtocol.XiaomiGateway2),
                registrations.Any(entry => entry.Protocol is DeviceProtocol.LumiMqtt or DeviceProtocol.LumiBle or DeviceProtocol.LumiMesh),
                registrations.Any(entry => entry.Protocol is DeviceProtocol.LumiMqtt or DeviceProtocol.LumiBle or DeviceProtocol.LumiMesh),
                HasProtocol(registrations, DeviceProtocol.LumiMqtt)
            }.Select(supported => supported ? "yes" : "no").ToArray();

            Assert.True(readmeColumns.SequenceEqual(expectedColumns),
                $"{deviceType.Name} ({marketModel}): README=[{string.Join(", ", readmeColumns)}], " +
                $"code=[{string.Join(", ", expectedColumns)}].");
        }

        var expectedMarketModels = deviceTypes.Select(type => GetConstant(type, "MARKET_MODEL")).ToArray();
        foreach (var row in rows)
            Assert.True(expectedMarketModels.Any(model => ContainsMarketModel(row, model)),
                $"README row has no matching supported device: {row}");
    }

    [Fact]
    public void Wifi_Table_Contains_Every_Supported_Device_Model()
    {
        var rows = ReadTableRows("## Supported wifi devices", row => row.Contains('|'));
        var deviceTypes = typeof(MiioDevice).Assembly.GetTypes()
            .Where(type => type.IsClass && !type.IsAbstract &&
                type.Namespace == typeof(MiioDevice).Namespace &&
                typeof(MiioDevice).IsAssignableFrom(type) &&
                type != typeof(MiotGenericDevice) &&
                HasConstant(type, "MARKET_MODEL") &&
                HasConstant(type, "MODEL"))
            .ToArray();

        foreach (var deviceType in deviceTypes)
        {
            var marketModel = GetConstant(deviceType, "MARKET_MODEL");
            var model = GetConstant(deviceType, "MODEL");
            Assert.True(rows.Any(row =>
                    row.Contains(marketModel, StringComparison.Ordinal) &&
                    row.Contains(model, StringComparison.Ordinal)),
                $"{deviceType.Name} ({marketModel}, {model}) is missing from the README Wi-Fi table.");
        }
    }

    private static bool HasProtocol((DeviceProtocol Protocol, string Model, int Pdid, Type Type)[] registrations,
        DeviceProtocol protocol) => registrations.Any(entry => entry.Protocol == protocol);

    private static bool ContainsMarketModel(string row, string model) =>
        Regex.IsMatch(row, $@"(?<![A-Za-z0-9]){Regex.Escape(model)}(?![A-Za-z0-9])");

    private static bool HasConstant(Type type, string name) => type.GetField(name, PublicStatic) is not null;

    private static string GetConstant(Type type, string name) =>
        type.GetField(name, PublicStatic)?.GetRawConstantValue()?.ToString()
        ?? throw new InvalidOperationException($"{type.Name} has no public constant {name}.");

    private static string[] ReadTableRows(string heading, Func<string, bool> isRow)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "MiHome.sln")))
            root = root.Parent;
        Assert.NotNull(root);

        var readme = File.ReadAllText(Path.Combine(root!.FullName, "README.md"));
        var sectionStart = readme.IndexOf(heading, StringComparison.Ordinal);
        Assert.True(sectionStart >= 0, $"README section '{heading}' was not found.");
        var sectionEnd = readme.IndexOf("\n## ", sectionStart + heading.Length, StringComparison.Ordinal);
        if (sectionEnd < 0) sectionEnd = readme.Length;

        return readme[(sectionStart + heading.Length)..sectionEnd]
            .Split('\n')
            .Select(line => line.Trim())
            .Where(isRow)
            .ToArray();
    }
}
