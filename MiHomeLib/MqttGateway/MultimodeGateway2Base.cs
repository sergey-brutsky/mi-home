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

/// <summary>Shared miIO commands and MQTT discovery for the Multimode Gateway 2 variants.</summary>
public abstract class MultimodeGateway2Base : MqttGatewayBase
{
    private protected MultimodeGateway2Base(MqttGatewayOptions options, string endMarker)
        : this(ConnectionOptions.Validate(options, requireDid: true).Ip, options.Token, options.Did,
            options.MqttPort, endMarker, options.LoggerFactory, options.MiioResponseTimeout, options.ReconnectDelays)
    {
        DiscoverNewDevices = options.DiscoverNewDevices;
    }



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
    
    /// <summary>Network access modes reported and accepted by the gateway.</summary>
    public enum AccessModeValue
    {
        /// <summary>Wired LAN access.</summary>
        LAN = 0,
        /// <summary>2.4 GHz wireless access.</summary>
        Wireless2G = 1,
        /// <summary>5 GHz wireless access.</summary>
        Wireless5G = 2,
    }


    /// <summary>Reads the access mode of the gateway.</summary>
    public async Task<AccessModeValue> GetAccessModeAsync(CancellationToken cancellationToken = default)
    {
        return WarnIfUndefined(await ReadMiotValueAsync(2, 1, _did, raw => (AccessModeValue)ushort.Parse(raw, CultureInfo.InvariantCulture), cancellationToken).ConfigureAwait(false), 2, 1);
    }


    /// <summary>Sets the access mode of the gateway.</summary>
    public Task SetAccessModeAsync(AccessModeValue value, CancellationToken cancellationToken = default)
    {
        return SetMiotPropertyAsync(2, 1, _did!, value, cancellationToken);
    }


    /// <summary>Reads whether the do-not-disturb mode is enabled.</summary>
    public async Task<bool> GetDoNotDisturbModeEnabledAsync(CancellationToken cancellationToken = default)
    {
        return await ReadMiotValueAsync(6, 1, _did, raw => int.Parse(raw, CultureInfo.InvariantCulture), cancellationToken).ConfigureAwait(false) == 1;
    }


    /// <summary>Enables or disables the do-not-disturb mode.</summary>
    public Task SetDoNotDisturbModeEnabledAsync(bool value, CancellationToken cancellationToken = default)
    {
        return SetMiotPropertyAsync(6, 1, _did!, value ? 1 : 0, cancellationToken);
    }


    /// <summary>Reads the start and end time of the do-not-disturb mode.</summary>
    public async Task<(ushort startHour, ushort startMinute, ushort endHour, ushort endMinute)> GetDoNotDisturbEffectiveTimeAsync(CancellationToken cancellationToken = default)
    {
        return await ReadMiotValueAsync(6, 2, _did, GatewayTimeRange.Parse, cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Sets the start and end time of the do-not-disturb mode.</summary>
    public Task SetDoNotDisturbEffectiveTimeAsync((ushort startHour, ushort startMinute, ushort endHour, ushort endMinute) value, CancellationToken cancellationToken = default)
    {
        var hours = GatewayTimeRange.Format(value.startHour, value.startMinute, value.endHour, value.endMinute);
        return SetMiotPropertyAsync(6, 2, _did!, hours, cancellationToken);
    }


    /// <summary>Reads the brightness of the LED indicator, 0–100.</summary>
    public async Task<ushort> GetLedIndicatorBrightnessAsync(CancellationToken cancellationToken = default)
    {
        return await ReadMiotValueAsync(6, 3, _did, raw => ushort.Parse(raw, CultureInfo.InvariantCulture), cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Sets the brightness of the LED indicator, 0–100.</summary>
    public Task SetLedIndicatorBrightnessAsync(ushort value, CancellationToken cancellationToken = default)
    {
        if (value > 100) throw new ArgumentOutOfRangeException(nameof(value), value, "Brightness must be within 0-100.");
        return SetMiotPropertyAsync(6, 3, _did!, value, cancellationToken);
    }
}
