using System;
using System.Globalization;
using System.Text.Json;
using MiHomeLib.MiioDevices.Internal;

namespace MiHomeLib.MiioDevices;

/// <summary>Wireless network details reported by a miIO device.</summary>
public sealed record MiioWifiInfo(string Ssid, string Bssid, int Rssi, int Frequency);

/// <summary>Network interface details reported by a miIO device.</summary>
public sealed record MiioNetworkInfo(string Ip, string Mask, string Gateway);

/// <summary>Device and network information returned by a miIO.info request.</summary>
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
        string Text(JsonElement parent, string name, string path) =>
            MiioResponseReader.StringProperty(parent, name, $"{operation} {path}");
        int Number(JsonElement parent, string name, string path) => MiioResponseReader.ConvertValue(
            () => int.Parse(MiioResponseReader.Property(parent, name, $"{operation} {path}").ToString(), CultureInfo.InvariantCulture),
            $"{operation} {path}");

        var uptime = MiioResponseReader.ConvertValue(() => uint.Parse(
            MiioResponseReader.Property(info, "life", $"{operation} life").ToString(), CultureInfo.InvariantCulture),
            $"{operation} life");
        // Some Gateway2 firmware versions omit miio_ver.
        var miioVersion = info.TryGetProperty("miio_ver", out _) ? Text(info, "miio_ver", "miio_ver") : string.Empty;
        var mac = Text(info, "mac", "mac");
        var firmwareVersion = Text(info, "fw_ver", "fw_ver");
        var hardware = Text(info, "hw_ver", "hw_ver");
        var model = info.TryGetProperty("model", out var modelValue) && modelValue.ValueKind == JsonValueKind.String
            ? modelValue.GetString() : null;
        var ap = MiioResponseReader.Object(MiioResponseReader.Property(info, "ap", $"{operation} ap"), $"{operation} ap");
        var wifi = new MiioWifiInfo(
            Text(ap, "ssid", "ap.ssid"),
            Text(ap, "bssid", "ap.bssid"),
            Number(ap, "rssi", "ap.rssi"),
            ap.TryGetProperty("freq", out _) ? Number(ap, "freq", "ap.freq") : 0);
        var network = MiioResponseReader.Object(MiioResponseReader.Property(info, "netif", $"{operation} netif"), $"{operation} netif");

        return new MiioDeviceInfo(
            model,
            firmwareVersion,
            hardware,
            miioVersion,
            mac,
            uptime,
            wifi,
            new MiioNetworkInfo(
                Text(network, "localIp", "netif.localIp"),
                Text(network, "mask", "netif.mask"),
                Text(network, "gw", "netif.gw")));
    }
}
