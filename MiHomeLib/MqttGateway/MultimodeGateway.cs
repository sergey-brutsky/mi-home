using MiHomeLib.MiioDevices.Internal;
using MiHomeLib.Helpers;
using MiHomeLib.MqttGateway.Discovery;
// Partial support for this device has been implemented on top of https://home.miot-spec.com/spec/lumi.gateway.mgl03
// Your contributions are appreciated
using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;
using MiHomeLib.MiioDevices;


namespace MiHomeLib.MqttGateway;

/// <summary>
/// Xiaomi Multimode Gateway (CN) ZNDMWG03LM
/// </summary>    
public sealed class MultimodeGateway : MqttGatewayBase
{
    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "ZNDMWG03LM";
    /// <summary>Model ID reported by the gateway.</summary>
    public const string MODEL = "lumi.gateway.mgl03";
    private readonly Dictionary<ArmingModeValue, ushort> _delayTimeMap = new()
    {
        { ArmingModeValue.Basic, 9 },
        { ArmingModeValue.Home, 12 },
        { ArmingModeValue.Away, 15 },
        { ArmingModeValue.Sleep, 18 },
    };

    private readonly Dictionary<ArmingModeValue, ushort> _alarmDurationMap = new()
    {
        { ArmingModeValue.Basic, 10 },
        { ArmingModeValue.Home, 13 },
        { ArmingModeValue.Away, 16 },
        { ArmingModeValue.Sleep, 19 },
    };

    private readonly Dictionary<ArmingModeValue, ushort> _alarmVolumeMap = new()
    {
        { ArmingModeValue.Basic, 11 },
        { ArmingModeValue.Home, 14 },
        { ArmingModeValue.Away, 17 },
        { ArmingModeValue.Sleep, 20 },
    };

    /// <summary>Arming modes supported by the gateway.</summary>
    public enum ArmingModeValue
    {
        /// <summary>Basic arming mode.</summary>
        Basic = 0,
        /// <summary>Home arming mode.</summary>
        Home = 1,
        /// <summary>Away arming mode.</summary>
        Away = 2,
        /// <summary>Sleep arming mode.</summary>
        Sleep = 3,
    }

    /// <summary>Alarm states reported by the gateway.</summary>
    public enum AlarmStateValue
    {
        /// <summary>No active alarm.</summary>
        NoAlarm = 0,
        /// <summary>A security alarm is active.</summary>
        SecurityAlarm = 1,
        /// <summary>A non-security alarm is active.</summary>
        NonSecurityAlarm = 2,
    }

    /// <summary>Volume levels accepted by the gateway.</summary>
    public enum VolumeLevelValue
    {
        /// <summary>Silent volume level.</summary>
        Silent = 0,
        /// <summary>Low volume level.</summary>
        Low = 1,
        /// <summary>Medium volume level.</summary>
        Middle = 2,
        /// <summary>High volume level.</summary>
        High = 3,
    }

    /// <summary>Creates a gateway with default connection settings.</summary>
    public MultimodeGateway(string ip, string token) : this(ip, token, "", 1883, null, null, null) { }

    /// <summary>Creates a gateway with the supplied settings. The constructor makes no network requests; the connection is opened by ConnectAsync or by the first call that needs it.</summary>
    public MultimodeGateway(MqttGatewayOptions options) : this(options, 54321, null) { }

    internal MultimodeGateway(MqttGatewayOptions options, int miioPort, IDevicesDiscoverer? devicesDiscoverer)
        : this(ConnectionOptions.Validate(options, requireDid: false).Ip, options.Token, options.Did,
            options.MqttPort, options.LoggerFactory, options.MiioResponseTimeout, options.ReconnectDelays, miioPort, devicesDiscoverer)
    {
        DiscoverNewDevices = options.DiscoverNewDevices;
    }



    private MultimodeGateway(string ip, string token, string did, int port, ILoggerFactory? loggerFactory,
        TimeSpan? miioTimeout, System.Collections.Generic.IReadOnlyList<TimeSpan>? reconnectDelays, int miioPort = 54321,
        IDevicesDiscoverer? devicesDiscoverer = null)
        : this(did, CreateTransports(ip, token, port, loggerFactory, includeBle: true, miioTimeout, reconnectDelays, miioPort),
            devicesDiscoverer ?? new CommonDevicesDiscoverer(ip, 23, "admin", "# ", "/data/zigbee/device.info", "/data/miio/mible_local.db",
                logger: MiHomeLogging.Resolve(loggerFactory).CreateLogger<CommonDevicesDiscoverer>()), loggerFactory) { }

    private MultimodeGateway(string did, (IMiioTransport First, IMqttTransport Second) transports,
        IDevicesDiscoverer devicesDiscoverer, ILoggerFactory? loggerFactory)
        : this(did, transports.First, transports.Second, devicesDiscoverer, loggerFactory) { }

    internal MultimodeGateway(string did, IMiioTransport miioTransport, IMqttTransport mqttTransport, IDevicesDiscoverer devicesDiscoverer, ILoggerFactory? loggerFactory = null)
        : base(did, miioTransport, mqttTransport, devicesDiscoverer, loggerFactory)
    {
    }


    /// <summary>Reads whether the LED of the gateway is enabled.</summary>
    public async Task<bool> GetLedEnabledAsync(CancellationToken cancellationToken = default)
    {
        return await ReadMiotValueAsync(6, 6, _did, raw => int.Parse(raw, CultureInfo.InvariantCulture), cancellationToken).ConfigureAwait(false) == 1;
    }


    /// <summary>Enables or disables the LED of the gateway.</summary>
    public Task SetLedEnabledAsync(bool value, CancellationToken cancellationToken = default)
    {
        return SetMiotPropertyAsync(6, 6, _did!, value ? 1 : 0, cancellationToken);
    }


    /// <summary>Reads the current arming mode.</summary>
    public async Task<ArmingModeValue> GetArmingModeAsync(CancellationToken cancellationToken = default)
    {
        return WarnIfUndefined(await ReadMiotValueAsync(3, 1, _did, raw => (ArmingModeValue)ushort.Parse(raw, CultureInfo.InvariantCulture), cancellationToken).ConfigureAwait(false), 3, 1);
    }


    /// <summary>Sets the arming mode.</summary>
    public Task SetArmingModeAsync(ArmingModeValue value, CancellationToken cancellationToken = default)
    {
        return SetMiotPropertyAsync(3, 1, _did!, value, cancellationToken);
    }


    /// <summary>Reads the alarm state of the gateway.</summary>
    public async Task<AlarmStateValue> GetAlarmStateAsync(CancellationToken cancellationToken = default)
    {
        return WarnIfUndefined(await ReadMiotValueAsync(3, 22, _did, raw => (AlarmStateValue)byte.Parse(raw, CultureInfo.InvariantCulture), cancellationToken).ConfigureAwait(false), 3, 22);
    }


    /// <summary>Sets the alarm state of the gateway.</summary>
    public Task SetAlarmStateAsync(AlarmStateValue value, CancellationToken cancellationToken = default)
    {
        return SetMiotPropertyAsync(3, 22, _did!, value, cancellationToken);
    }


    /// <summary>Reads the delay before the alarm sounds in the given arming mode, 0–60.</summary>
    public async Task<byte> GetDelayTimeForArmingModeAsync(ArmingModeValue armingMode, CancellationToken cancellationToken = default)
    {
        ValidateEnum(armingMode, nameof(armingMode));
        return await ReadMiotValueAsync(3, _delayTimeMap[armingMode], _did, raw => byte.Parse(raw, CultureInfo.InvariantCulture), cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Sets the delay before the alarm sounds in the given arming mode, 0–60.</summary>
    public Task SetDelayTimeForArmingModeAsync(ArmingModeValue armingMode, byte delayTime, CancellationToken cancellationToken = default)
    {
        ValidateEnum(armingMode, nameof(armingMode));
        if (delayTime > 60) throw new ArgumentOutOfRangeException(nameof(delayTime), delayTime, "Delay time should be in range 0 - 60");

        return SetMiotPropertyAsync(3, _delayTimeMap[armingMode], _did!, delayTime, cancellationToken);
    }


    /// <summary>Reads how long the alarm sounds in the given arming mode.</summary>
    public async Task<uint> GetAlarmDurationForArmingModeAsync(ArmingModeValue armingMode, CancellationToken cancellationToken = default)
    {
        ValidateEnum(armingMode, nameof(armingMode));
        return await ReadMiotValueAsync(3, _alarmDurationMap[armingMode], _did, raw => uint.Parse(raw, CultureInfo.InvariantCulture), cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Sets how long the alarm sounds in the given arming mode, 0–2147483647.</summary>
    public Task SetAlarmDurationForArmingModeAsync(ArmingModeValue armingMode, uint durationTime, CancellationToken cancellationToken = default)
    {
        ValidateEnum(armingMode, nameof(armingMode));
        if (durationTime > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(durationTime), durationTime, "Duration time should be in range 0 - 2147483647");

        return SetMiotPropertyAsync(3, _alarmDurationMap[armingMode], _did!, durationTime, cancellationToken);
    }


    /// <summary>Reads the alarm volume in the given arming mode.</summary>
    public async Task<VolumeLevelValue> GetAlarmVolumeForArmingModeAsync(ArmingModeValue armingMode, CancellationToken cancellationToken = default)
    {
        ValidateEnum(armingMode, nameof(armingMode));
        return WarnIfUndefined(await ReadMiotValueAsync(3, _alarmVolumeMap[armingMode], _did, raw => (VolumeLevelValue)byte.Parse(raw, CultureInfo.InvariantCulture), cancellationToken).ConfigureAwait(false), 3, _alarmVolumeMap[armingMode]);
    }


    /// <summary>Sets the alarm volume in the given arming mode.</summary>
    public Task SetAlarmVolumeForArmingModeAsync(ArmingModeValue armingMode, VolumeLevelValue volumeLevel, CancellationToken cancellationToken = default)
    {
        ValidateEnum(armingMode, nameof(armingMode));
        return SetMiotPropertyAsync(3, _alarmVolumeMap[armingMode], _did!, volumeLevel, cancellationToken);
    }

    /// <inheritdoc/>
    public override string ToString() => $"Model: {MARKET_MODEL} {MODEL}";
}
