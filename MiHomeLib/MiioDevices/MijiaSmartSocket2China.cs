using MiHomeLib.MiioDevices.Internal;
using System.Threading.Tasks;
// Partial support for this device has been implemented on top of https://home.miot-spec.com/spec/chuangmi.plug.212a01
// Your contributions are appreciated
using System;

namespace MiHomeLib.MiioDevices;

public class MijiaSmartSocket2China : MiotGenericDevice
{
    public const string MARKET_MODEL = "ZNCZ07CM";
    public const string MODEL = "chuangmi.plug.212a01";

    public MijiaSmartSocket2China(string ip, string token) : this(new MiioTransport(ip, token), new Random().Next(0, 1000)) { }

    /// <summary>Creates a device with the supplied connection settings, including its initial miIO.info request in 3.x. From 4.0, network requests are deferred until needed.</summary>
    public MijiaSmartSocket2China(MiioDeviceOptions options) : this(ConnectionOptions.CreateMiio(options), new Random().Next(0, 1000)) { }

    internal MijiaSmartSocket2China(IMiioTransport transport, int initialIdExternal = 0) : base("", transport, initialIdExternal, null)
    {}

    /// <summary>
    /// Get power state on/off
    /// </summary>
    [Obsolete("Use GetPowerStateAsync. Synchronous methods will be removed in 4.0; from synchronous code call GetPowerStateAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public bool GetPowerState() => RunSync(GetPowerStateAsync);

    /// <inheritdoc cref="GetPowerState"/>
    public async Task<bool> GetPowerStateAsync() => await ReadMiotValueAsync(2, 1, bool.Parse).ConfigureAwait(false);

    /// <summary>
    /// Turn on power on the plug
    /// </summary>
    [Obsolete("Use TurnOnAsync. Synchronous methods will be removed in 4.0; from synchronous code call TurnOnAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public void TurnOn() => RunSync(() => TurnOnAsync());

    /// <inheritdoc cref="TurnOn"/>
    public async Task TurnOnAsync() => await SetMiotPropertyAsync(2, 1, true).ConfigureAwait(false);

    /// <summary>
    /// Turn off power on the plug
    /// </summary>
    [Obsolete("Use TurnOffAsync. Synchronous methods will be removed in 4.0; from synchronous code call TurnOffAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public void TurnOff() => RunSync(() => TurnOffAsync());

    /// <inheritdoc cref="TurnOff"/>
    public async Task TurnOffAsync() => await SetMiotPropertyAsync(2, 1, false).ConfigureAwait(false);

    /// <summary>
    /// Toggle power of the plug
    /// </summary>
    [Obsolete("Use TogglePowerAsync. Synchronous methods will be removed in 4.0; from synchronous code call TogglePowerAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public void TogglePower() => RunSync(() => TogglePowerAsync());

    /// <inheritdoc cref="TogglePower"/>
    public async Task TogglePowerAsync() => await SetMiotPropertyOnceAsync(4, 6, true).ConfigureAwait(false);
    
    /// <summary>
    /// Enable/disable led indicator of the plug
    /// </summary>
    [Obsolete("Use GetLedEnabledAsync. Synchronous methods will be removed in 4.0; from synchronous code call GetLedEnabledAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public bool GetLedEnabled() => RunSync(GetLedEnabledAsync);

    /// <summary>Sets LedEnabled on the device.</summary>
    [Obsolete("Use SetLedEnabledAsync. Synchronous methods will be removed in 4.0; from synchronous code call SetLedEnabledAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public void SetLedEnabled(bool value) => RunSync(() => SetLedEnabledAsync(value));

    /// <inheritdoc cref="GetLedEnabled"/>
    public async Task<bool> GetLedEnabledAsync() => await ReadMiotValueAsync(3, 1, bool.Parse).ConfigureAwait(false);

    /// <inheritdoc cref="SetLedEnabled"/>
    public async Task SetLedEnabledAsync(bool value)
    {
        await SetMiotPropertyAsync(3, 1, value).ConfigureAwait(false);
    }

    // Native timer functions are not implemented, because it's super unclear how they work !
    // If you know how they work, please contribute


    /// <summary>
    /// Get plug temperature in celsius, range 0 - 255
    /// </summary>
    [Obsolete("Use GetTemperatureAsync. Synchronous methods will be removed in 4.0; from synchronous code call GetTemperatureAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public byte GetTemperature() => RunSync(GetTemperatureAsync);

    /// <inheritdoc cref="GetTemperature"/>
    public async Task<byte> GetTemperatureAsync() => await ReadMiotValueAsync(2, 6, value => byte.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).ConfigureAwait(false);

    /// <summary>
    /// Get electric current in ampere
    /// </summary>
    [Obsolete("Use GetElectricCurrentAsync. Synchronous methods will be removed in 4.0; from synchronous code call GetElectricCurrentAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public ushort GetElectricCurrent() => RunSync(GetElectricCurrentAsync);

    /// <inheritdoc cref="GetElectricCurrent"/>
    public async Task<ushort> GetElectricCurrentAsync() => await ReadMiotValueAsync(5, 2, value => ushort.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).ConfigureAwait(false);

    /// <summary>
    /// Get plug voltage in volts
    /// </summary>
    [Obsolete("Use GetVoltageAsync. Synchronous methods will be removed in 4.0; from synchronous code call GetVoltageAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public ushort GetVoltage() => RunSync(GetVoltageAsync);

    /// <inheritdoc cref="GetVoltage"/>
    public async Task<ushort> GetVoltageAsync() => await ReadMiotValueAsync(5, 3, value => ushort.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).ConfigureAwait(false);

    /// <summary>
    /// Get plug power in watts
    /// </summary>
    [Obsolete("Use GetElectricPowerAsync. Synchronous methods will be removed in 4.0; from synchronous code call GetElectricPowerAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public float GetElectricPower() => RunSync(GetElectricPowerAsync);

    /// <inheritdoc cref="GetElectricPower"/>
    public async Task<float> GetElectricPowerAsync() => await ReadMiotValueAsync(5, 6, value => uint.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).ConfigureAwait(false)/100.0f;

    /// <summary>
    /// Enable/disable over power protection
    /// </summary>
    [Obsolete("Use GetOverPowerEnabledAsync. Synchronous methods will be removed in 4.0; from synchronous code call GetOverPowerEnabledAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public bool GetOverPowerEnabled() => RunSync(GetOverPowerEnabledAsync);

    /// <summary>Sets OverPowerEnabled on the device.</summary>
    [Obsolete("Use SetOverPowerEnabledAsync. Synchronous methods will be removed in 4.0; from synchronous code call SetOverPowerEnabledAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public void SetOverPowerEnabled(bool value) => RunSync(() => SetOverPowerEnabledAsync(value));

    /// <inheritdoc cref="GetOverPowerEnabled"/>
    public async Task<bool> GetOverPowerEnabledAsync() => await ReadMiotValueAsync(7, 1, bool.Parse).ConfigureAwait(false);

    /// <inheritdoc cref="SetOverPowerEnabled"/>
    public async Task SetOverPowerEnabledAsync(bool value)
    {
        await SetMiotPropertyAsync(7, 1, value).ConfigureAwait(false);
    }

    /// <summary>
    /// Get/Set threshold in watts for over power protections
    /// </summary>
    [Obsolete("Use GetOverPowerThresholdAsync. Synchronous methods will be removed in 4.0; from synchronous code call GetOverPowerThresholdAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public ushort GetOverPowerThreshold() => RunSync(GetOverPowerThresholdAsync);

    /// <summary>Sets OverPowerThreshold on the device.</summary>
    [Obsolete("Use SetOverPowerThresholdAsync. Synchronous methods will be removed in 4.0; from synchronous code call SetOverPowerThresholdAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    public void SetOverPowerThreshold(ushort value) => RunSync(() => SetOverPowerThresholdAsync(value));

    /// <inheritdoc cref="GetOverPowerThreshold"/>
    public async Task<ushort> GetOverPowerThresholdAsync() => await ReadMiotValueAsync(7, 2, value => ushort.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).ConfigureAwait(false);

    /// <inheritdoc cref="SetOverPowerThreshold"/>
    public async Task SetOverPowerThresholdAsync(ushort value)
    {
        if (value > 65525) throw new ArgumentOutOfRangeException(nameof(value), value, "Over power threshold should be in range 0 - 65525");
        await SetMiotPropertyAsync(7, 2, value).ConfigureAwait(false);
    }

    public override string ToString() => GetDeviceInfo(MARKET_MODEL, MODEL);
}

