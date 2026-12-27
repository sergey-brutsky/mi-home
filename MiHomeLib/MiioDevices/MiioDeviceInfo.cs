using System;
using System.Globalization;
using System.Text.Json;
using MiHomeLib.MiioDevices.Internal;

namespace MiHomeLib.MiioDevices;

/// <summary>Wireless network details reported by a miIO device.</summary>
public sealed record MiioWifiInfo(string Ssid, string Bssid, int Rssi, int Frequency);

/// <summary>Network interface details reported by a miIO device.</summary>
public sealed record MiioNetworkInfo(string Ip, string Mask, string Gateway);

/// <summary>
/// Device and network information returned by a miIO.info request. Fields the device does not report are empty strings or 0.
/// </summary>
public sealed record MiioDeviceInfo(
    string? Model,
    string FirmwareVersion,
    string Hardware,
    string MiioVersion,
    string Mac,
    uint UptimeSeconds,
    MiioWifiInfo Wifi,
    MiioNetworkInfo Network)
{
    internal static MiioDeviceInfo Parse(string response)
    {
        const string operation = "Unable to read miIO.info";
        using var document = MiioResponseReader.Parse(response, operation);
        var info = MiioResponseReader.Object(document.RootElement.GetProperty("result"), operation);
        // Firmware versions differ in which fields they report (some Gateway2 firmware omits miio_ver), so a missing
        // field takes its default. A field that is present with a wrong type or format is still an error.
        string Text(JsonElement? parent, string name, string path) =>
            parent is { } value && value.TryGetProperty(name, out _)
                ? MiioResponseReader.StringProperty(value, name, $"{operation} {path}")
                : string.Empty;
        int Number(JsonElement? parent, string name, string path) =>
            parent is { } value && value.TryGetProperty(name, out var number)
                ? MiioResponseReader.ConvertValue(() => int.Parse(number.ToString(), CultureInfo.InvariantCulture), $"{operation} {path}")
                : 0;
        JsonElement? Section(string name) =>
            info.TryGetProperty(name, out var section) ? MiioResponseReader.Object(section, $"{operation} {name}") : null;

        var uptime = info.TryGetProperty("life", out var life)
            ? MiioResponseReader.ConvertValue(() => uint.Parse(life.ToString(), CultureInfo.InvariantCulture), $"{operation} life")
            : 0;
        var model = info.TryGetProperty("model", out var modelValue) && modelValue.ValueKind == JsonValueKind.String
            ? modelValue.GetString() : null;
        var ap = Section("ap");
        var network = Section("netif");

        return new MiioDeviceInfo(
            model,
            Text(info, "fw_ver", "fw_ver"),
            Text(info, "hw_ver", "hw_ver"),
            Text(info, "miio_ver", "miio_ver"),
            Text(info, "mac", "mac"),
            uptime,
            new MiioWifiInfo(
                Text(ap, "ssid", "ap.ssid"),
                Text(ap, "bssid", "ap.bssid"),
                Number(ap, "rssi", "ap.rssi"),
                Number(ap, "freq", "ap.freq")),
            new MiioNetworkInfo(
                Text(network, "localIp", "netif.localIp"),
                Text(network, "mask", "netif.mask"),
                Text(network, "gw", "netif.gw")));
    }
}
