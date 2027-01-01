using MiHomeLib.MiioDevices.Internal;
using MiHomeLib.Helpers;
using MiHomeLib.MqttGateway.Discovery;
// Partial support for this device has been implemented on top of https://home.miot-spec.com/s/lumi.gateway.aqcn02
// Your contributions are appreciated
using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiHomeLib.MiioDevices;


namespace MiHomeLib.MqttGateway;

/// <summary>
/// Aqara Hub E1 (China) ZHWG16LM
/// </summary>
public sealed class AqaraHubE1China : MqttGatewayBase
{
    private const int NIGHT_MODE_SERVICE = 6;
    private const int NIGHT_MODE_ENABLED = 1;
    private const int NIGHT_MODE_HOURS = 2;
    private const int HOTSPOT_SERVICE = 19;
    private const int HOTSPOT_ENABLED = 1;
    private const int HOTSPOT_NAME = 2;
    private const int HOTSPOT_PASSWORD = 3;
    private const int HOTSPOT_CLIENTS = 4;

    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "ZHWG16LM";
    /// <summary>Model ID reported by the gateway.</summary>
    public const string MODEL = "lumi.gateway.aqcn02";
    /// <summary>Creates a gateway with default connection settings.</summary>
    public AqaraHubE1China(string ip, string token, string did) : this(ip, token, did, 1883, null, null, null) { }

    /// <summary>Creates a gateway with the supplied settings. The constructor makes no network requests; the connection is opened by ConnectAsync or by the first call that needs it.</summary>
    public AqaraHubE1China(MqttGatewayOptions options)
        : this(ConnectionOptions.Validate(options, requireDid: true).Ip, options.Token, options.Did,
            options.MqttPort, options.LoggerFactory, options.MiioResponseTimeout, options.ReconnectDelays)
    {
        DiscoverNewDevices = options.DiscoverNewDevices;
    }



    private AqaraHubE1China(string ip, string token, string did, int port, ILoggerFactory? loggerFactory,
        TimeSpan? miioTimeout, System.Collections.Generic.IReadOnlyList<TimeSpan>? reconnectDelays)
        : this(did, CreateTransports(ip, token, port, loggerFactory, includeBle: false, miioTimeout, reconnectDelays),
            new CommonDevicesDiscoverer(ip, 23, "root", "/ # ", "/data/zigbee/device.info", "",
                logger: MiHomeLogging.Resolve(loggerFactory).CreateLogger<CommonDevicesDiscoverer>()), loggerFactory) { }

    private AqaraHubE1China(string did, (IMiioTransport First, IMqttTransport Second) transports,
        IDevicesDiscoverer devicesDiscoverer, ILoggerFactory? loggerFactory)
        : this(did, transports.First, transports.Second, devicesDiscoverer, loggerFactory) { }

    internal AqaraHubE1China(string did, IMiioTransport miioTransport, IMqttTransport mqttTransport, IDevicesDiscoverer devicesDiscoverer, ILoggerFactory? loggerFactory = null)
        : base(did, miioTransport, mqttTransport, devicesDiscoverer, loggerFactory)
    {
    }

    // This gateway has no BLE or Mesh devices.
    private protected sealed override Task DiscoverBleAndMeshDevices() => Task.CompletedTask;


    /// <summary>Reads whether the night mode of the hub is enabled.</summary>
    public async Task<bool> GetNightModeEnabledAsync(CancellationToken cancellationToken = default)
    {
        return await ReadMiotValueAsync(NIGHT_MODE_SERVICE, NIGHT_MODE_ENABLED, _did, raw => short.Parse(raw, CultureInfo.InvariantCulture), cancellationToken).ConfigureAwait(false) == 1;
    }


    /// <summary>Enables or disables the night mode of the hub.</summary>
    public Task SetNightModeEnabledAsync(bool value, CancellationToken cancellationToken = default)
    {
        return SetMiotPropertyAsync(NIGHT_MODE_SERVICE, NIGHT_MODE_ENABLED, _did!, value ? 1 : 0, cancellationToken);
    }


    /// <summary>Reads the start and end time of the night mode.</summary>
    public async Task<(byte startHour, byte startMinute, byte endHour, byte endMinute)> GetNightModeEffectiveHoursAsync(CancellationToken cancellationToken = default)
    {
        var time = await ReadMiotValueAsync(NIGHT_MODE_SERVICE, NIGHT_MODE_HOURS, _did, GatewayTimeRange.Parse, cancellationToken).ConfigureAwait(false);
        return ((byte)time.startHour, (byte)time.startMinute, (byte)time.endHour, (byte)time.endMinute);
    }


    /// <summary>Sets the start and end time of the night mode.</summary>
    public Task SetNightModeEffectiveHoursAsync((byte startHour, byte startMinute, byte endHour, byte endMinute) value, CancellationToken cancellationToken = default)
    {
        var hours = GatewayTimeRange.Format(value.startHour, value.startMinute, value.endHour, value.endMinute);
        return SetMiotPropertyAsync(NIGHT_MODE_SERVICE, NIGHT_MODE_HOURS, _did!, hours, cancellationToken);
    }


    /// <summary>Reads whether the Wi-Fi hotspot of the hub is enabled.</summary>
    public async Task<bool> GetHotspotModeEnabledAsync(CancellationToken cancellationToken = default)
    {
        return await ReadMiotValueAsync(HOTSPOT_SERVICE, HOTSPOT_ENABLED, _did, bool.Parse, cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Enables or disables the Wi-Fi hotspot of the hub.</summary>
    public Task SetHotspotModeEnabledAsync(bool value, CancellationToken cancellationToken = default)
    {
        return SetMiotPropertyAsync(HOTSPOT_SERVICE, HOTSPOT_ENABLED, _did!, value, cancellationToken);
    }


    /// <summary>Reads the name of the Wi-Fi hotspot.</summary>
    public async Task<string> GetHotspotNameAsync(CancellationToken cancellationToken = default)
    {
        return await GetMiotPropertyAsync(HOTSPOT_SERVICE, HOTSPOT_NAME, _did, cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Sets the name of the Wi-Fi hotspot, up to 32 characters.</summary>
    public Task SetHotspotNameAsync(string value, CancellationToken cancellationToken = default)
    {
        if (value is null) throw new ArgumentNullException(nameof(value));
        if (value.Length > 32) throw new ArgumentOutOfRangeException(nameof(value), value, "Length must be within 0-32 characters.");
        return SetMiotPropertyAsync(HOTSPOT_SERVICE, HOTSPOT_NAME, _did!, value, cancellationToken);
    }


    /// <summary>Reads the password of the Wi-Fi hotspot.</summary>
    public async Task<string> GetHotspotPasswordAsync(CancellationToken cancellationToken = default)
    {
        return await GetMiotPropertyAsync(HOTSPOT_SERVICE, HOTSPOT_PASSWORD, _did, cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Sets the password of the Wi-Fi hotspot, up to 50 characters.</summary>
    public Task SetHotspotPasswordAsync(string value, CancellationToken cancellationToken = default)
    {
        if (value is null) throw new ArgumentNullException(nameof(value));
        if (value.Length > 50) throw new ArgumentOutOfRangeException(nameof(value), value, "Length must be within 0-50 characters.");
        return SetMiotPropertyAsync(HOTSPOT_SERVICE, HOTSPOT_PASSWORD, _did!, value, cancellationToken);
    }


    /// <summary>Reads the clients connected to the Wi-Fi hotspot: IP address, MAC address and name.</summary>
    public async Task<(string ip, string mac, string name)[]> GetHotspotClientsAsync(CancellationToken cancellationToken = default) =>
        await ReadMiotValueAsync(HOTSPOT_SERVICE, HOTSPOT_CLIENTS, _did, HotspotClientsParser.Parse, cancellationToken).ConfigureAwait(false);

    /// <inheritdoc/>
    public override string ToString() => $"Model: {MARKET_MODEL} {MODEL}";
}
