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

    public const string MARKET_MODEL = "ZHWG16LM";
    public const string MODEL = "lumi.gateway.aqcn02";
    /// <summary>Creates a gateway with default connection settings.</summary>
    public AqaraHubE1China(string ip, string token, string did) : this(ip, token, did, 1883, null, null, null) { }

    /// <summary>Creates a gateway and connects to miIO and MQTT in 3.x. From 4.0, connection is deferred until needed.</summary>
    public AqaraHubE1China(MqttGatewayOptions options)
        : this(ConnectionOptions.Validate(options, requireDid: true).Ip, options.Token, options.Did,
            options.MqttPort, options.LoggerFactory, options.MiioResponseTimeout, options.ReconnectDelays) { }



    private AqaraHubE1China(string ip, string token, string did, int port, ILoggerFactory? loggerFactory,
        TimeSpan? miioTimeout, System.Collections.Generic.IReadOnlyList<TimeSpan>? reconnectDelays)
        : this(did, CreateTransports(ip, token, port, loggerFactory, includeBle: false, miioTimeout, reconnectDelays),
            new CommonDevicesDiscoverer(ip, 23, "root", "/ # ", "/data/zigbee/device.info", ""), loggerFactory) { }

    private AqaraHubE1China(string did, (IMiioTransport First, IMqttTransport Second) transports,
        IDevicesDiscoverer devicesDiscoverer, ILoggerFactory? loggerFactory)
        : this(did, transports.First, transports.Second, devicesDiscoverer, loggerFactory) { }

    internal AqaraHubE1China(string did, IMiioTransport miioTransport, IMqttTransport mqttTransport, IDevicesDiscoverer devicesDiscoverer, ILoggerFactory? loggerFactory = null)
        : base(did, miioTransport, mqttTransport, devicesDiscoverer, loggerFactory)
    {
    }

    // This gateway doesn't suppport BLE devices, no need to discover them
    private protected sealed override Task DiscoverBleDevices() => Task.CompletedTask;

    // Mesh devices are not supported by this gateway either
    private protected sealed override Task DiscoverMeshDevices() => Task.CompletedTask;


    /// <inheritdoc cref="GetNightModeEnabledAsync"/>
    public async Task<bool> GetNightModeEnabledAsync(CancellationToken cancellationToken = default)
    {
        return short.Parse(await GetMiotPropertyAsync(NIGHT_MODE_SERVICE, NIGHT_MODE_ENABLED, _did, cancellationToken).ConfigureAwait(false), CultureInfo.InvariantCulture) == 1;
    }


    /// <inheritdoc cref="SetNightModeEnabledAsync"/>
    public Task SetNightModeEnabledAsync(bool value, CancellationToken cancellationToken = default)
    {
        return SetMiotPropertyAsync(NIGHT_MODE_SERVICE, NIGHT_MODE_ENABLED, _did!, value ? 1 : 0, cancellationToken);
    }


    /// <inheritdoc cref="GetNightModeEffectiveHoursAsync"/>
    public async Task<(byte startHour, byte startMinute, byte endHour, byte endMinute)> GetNightModeEffectiveHoursAsync(CancellationToken cancellationToken = default)
    {
        var time = GatewayTimeRange.Parse(await GetMiotPropertyAsync(NIGHT_MODE_SERVICE, NIGHT_MODE_HOURS, _did, cancellationToken).ConfigureAwait(false));
        return ((byte)time.startHour, (byte)time.startMinute, (byte)time.endHour, (byte)time.endMinute);
    }


    /// <inheritdoc cref="SetNightModeEffectiveHoursAsync"/>
    public Task SetNightModeEffectiveHoursAsync((byte startHour, byte startMinute, byte endHour, byte endMinute) value, CancellationToken cancellationToken = default)
    {
        var hours = GatewayTimeRange.Format(value.startHour, value.startMinute, value.endHour, value.endMinute);
        return SetMiotPropertyAsync(NIGHT_MODE_SERVICE, NIGHT_MODE_HOURS, _did!, hours, cancellationToken);
    }


    /// <inheritdoc cref="GetHotspotModeEnabledAsync"/>
    public async Task<bool> GetHotspotModeEnabledAsync(CancellationToken cancellationToken = default)
    {
        return bool.Parse(await GetMiotPropertyAsync(HOTSPOT_SERVICE, HOTSPOT_ENABLED, _did, cancellationToken).ConfigureAwait(false));
    }


    /// <inheritdoc cref="SetHotspotModeEnabledAsync"/>
    public Task SetHotspotModeEnabledAsync(bool value, CancellationToken cancellationToken = default)
    {
        return SetMiotPropertyAsync(HOTSPOT_SERVICE, HOTSPOT_ENABLED, _did!, value, cancellationToken);
    }


    /// <inheritdoc cref="GetHotspotNameAsync"/>
    public async Task<string> GetHotspotNameAsync(CancellationToken cancellationToken = default)
    {
        return await GetMiotPropertyAsync(HOTSPOT_SERVICE, HOTSPOT_NAME, _did, cancellationToken).ConfigureAwait(false);
    }


    /// <inheritdoc cref="SetHotspotNameAsync"/>
    public Task SetHotspotNameAsync(string value, CancellationToken cancellationToken = default)
    {
        if (value is null) throw new ArgumentNullException(nameof(value));
        if (value.Length > 32) throw new ArgumentOutOfRangeException(nameof(value), value, "Length must be within 0-32 characters.");
        return SetMiotPropertyAsync(HOTSPOT_SERVICE, HOTSPOT_NAME, _did!, value, cancellationToken);
    }


    /// <inheritdoc cref="GetHotspotPasswordAsync"/>
    public async Task<string> GetHotspotPasswordAsync(CancellationToken cancellationToken = default)
    {
        return await GetMiotPropertyAsync(HOTSPOT_SERVICE, HOTSPOT_PASSWORD, _did, cancellationToken).ConfigureAwait(false);
    }


    /// <inheritdoc cref="SetHotspotPasswordAsync"/>
    public Task SetHotspotPasswordAsync(string value, CancellationToken cancellationToken = default)
    {
        if (value is null) throw new ArgumentNullException(nameof(value));
        if (value.Length > 50) throw new ArgumentOutOfRangeException(nameof(value), value, "Length must be within 0-50 characters.");
        return SetMiotPropertyAsync(HOTSPOT_SERVICE, HOTSPOT_PASSWORD, _did!, value, cancellationToken);
    }


    /// <inheritdoc cref="GetHotspotClientsAsync"/>
    public async Task<(string ip, string mac, string name)[]> GetHotspotClientsAsync(CancellationToken cancellationToken = default) =>
        HotspotClientsParser.Parse(await GetMiotPropertyAsync(HOTSPOT_SERVICE, HOTSPOT_CLIENTS, _did, cancellationToken).ConfigureAwait(false));

    public override string ToString() => $"Model: {MARKET_MODEL} {MODEL}";
}
