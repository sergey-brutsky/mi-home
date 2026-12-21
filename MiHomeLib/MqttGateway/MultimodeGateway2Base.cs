using MiHomeLib.MiioDevices.Internal;
using MiHomeLib.Helpers;
using MiHomeLib.MqttGateway.Discovery;
using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiHomeLib.MiioDevices;


namespace MiHomeLib.MqttGateway;

public abstract class MultimodeGateway2Base : MqttGatewayBase
{
    private protected MultimodeGateway2Base(MqttGatewayOptions options, string endMarker)
        : this(ConnectionOptions.Validate(options, requireDid: true).Ip, options.Token, options.Did,
            options.MqttPort, endMarker, options.LoggerFactory, options.MiioResponseTimeout, options.ReconnectDelays) { }



    private protected MultimodeGateway2Base(string ip, string token, string did, int port, string endMarker, ILoggerFactory? loggerFactory,
        TimeSpan? miioTimeout, System.Collections.Generic.IReadOnlyList<TimeSpan>? reconnectDelays)
        : this(did, CreateTransports(ip, token, port, loggerFactory, includeBle: true, miioTimeout, reconnectDelays),
            new CommonDevicesDiscoverer(ip, 23, "root", endMarker, "/data/zigbee/device.info", "/data/local/miio_bt/mible_local.db",
                logger: MiHomeLogging.Resolve(loggerFactory).CreateLogger<CommonDevicesDiscoverer>()), loggerFactory) { }

    private MultimodeGateway2Base(string did, (IMiioTransport First, IMqttTransport Second) transports,
        IDevicesDiscoverer devicesDiscoverer, ILoggerFactory? loggerFactory)
        : this(did, transports.First, transports.Second, devicesDiscoverer, loggerFactory) { }

    // For unit tests only
    private protected MultimodeGateway2Base(string did, IMiioTransport miioTransport, IMqttTransport mqttTransport, IDevicesDiscoverer devicesDiscoverer) : base(did, miioTransport, mqttTransport, devicesDiscoverer) { }
    private protected MultimodeGateway2Base(string did, IMiioTransport miioTransport, IMqttTransport mqttTransport, IDevicesDiscoverer devicesDiscoverer, ILoggerFactory? loggerFactory)
        : base(did, miioTransport, mqttTransport, devicesDiscoverer, loggerFactory) { }
    
    public enum AccessModeValue
    {
        LAN = 0,
        Wireless2G = 1,
        Wireless5G = 2,
    }


    /// <inheritdoc cref="GetAccessModeAsync"/>
    public async Task<AccessModeValue> GetAccessModeAsync(CancellationToken cancellationToken = default)
    {
        return (AccessModeValue)ushort.Parse(await GetMiotPropertyAsync(2, 1, _did, cancellationToken).ConfigureAwait(false), CultureInfo.InvariantCulture);
    }


    /// <inheritdoc cref="SetAccessModeAsync"/>
    public Task SetAccessModeAsync(AccessModeValue value, CancellationToken cancellationToken = default)
    {
        return SetMiotPropertyAsync(2, 1, _did!, value, cancellationToken);
    }


    /// <inheritdoc cref="GetDoNotDisturbModeEnabledAsync"/>
    public async Task<bool> GetDoNotDisturbModeEnabledAsync(CancellationToken cancellationToken = default)
    {
        return int.Parse(await GetMiotPropertyAsync(6, 1, _did, cancellationToken).ConfigureAwait(false), CultureInfo.InvariantCulture) == 1;
    }


    /// <inheritdoc cref="SetDoNotDisturbModeEnabledAsync"/>
    public Task SetDoNotDisturbModeEnabledAsync(bool value, CancellationToken cancellationToken = default)
    {
        return SetMiotPropertyAsync(6, 1, _did!, value ? 1 : 0, cancellationToken);
    }


    /// <inheritdoc cref="GetDoNotDisturbEffectiveTimeAsync"/>
    public async Task<(ushort startHour, ushort startMinute, ushort endHour, ushort endMinute)> GetDoNotDisturbEffectiveTimeAsync(CancellationToken cancellationToken = default)
    {
        return GatewayTimeRange.Parse(await GetMiotPropertyAsync(6, 2, _did, cancellationToken).ConfigureAwait(false));
    }


    /// <inheritdoc cref="SetDoNotDisturbEffectiveTimeAsync"/>
    public Task SetDoNotDisturbEffectiveTimeAsync((ushort startHour, ushort startMinute, ushort endHour, ushort endMinute) value, CancellationToken cancellationToken = default)
    {
        var hours = GatewayTimeRange.Format(value.startHour, value.startMinute, value.endHour, value.endMinute);
        return SetMiotPropertyAsync(6, 2, _did!, hours, cancellationToken);
    }


    /// <inheritdoc cref="GetLedIndicatorBrightnessAsync"/>
    public async Task<ushort> GetLedIndicatorBrightnessAsync(CancellationToken cancellationToken = default)
    {
        return ushort.Parse(await GetMiotPropertyAsync(6, 3, _did, cancellationToken).ConfigureAwait(false), CultureInfo.InvariantCulture);
    }


    /// <inheritdoc cref="SetLedIndicatorBrightnessAsync"/>
    public Task SetLedIndicatorBrightnessAsync(ushort value, CancellationToken cancellationToken = default)
    {
        if (value > 100) throw new ArgumentOutOfRangeException(nameof(value), value, "Brightness must be within 0-100.");
        return SetMiotPropertyAsync(6, 3, _did!, value, cancellationToken);
    }
}
