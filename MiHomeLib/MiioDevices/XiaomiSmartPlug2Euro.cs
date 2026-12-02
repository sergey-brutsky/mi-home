using MiHomeLib.MiioDevices.Internal;
using System.Threading;
using System.Threading.Tasks;
// Partial support for this device has been implemented on top of https://home.miot-spec.com/spec/cuco.plug.v2eur
// Your contributions are appreciated
using System;

namespace MiHomeLib.MiioDevices;

public sealed class XiaomiSmartPlug2Euro : MiotGenericDevice
{
    public const string MARKET_MODEL = "ZNCZ302KK";
    public const string MODEL = "cuco.plug.v2eur";
    public enum PowerOnState
    {
        RestoreLast = 0,
        TurnOnPower = 1,
        TurnOffPower = 2
    }
    public enum CycleState
    {
        TurnOff = 0,
        TurnOn = 1,
        RestoreLast = 2
    }
    public enum FaultStateValue
    {
        NoFaults = 0,
        OverTemperature = 1,
        Overloaded = 2
    } 
    public XiaomiSmartPlug2Euro(string ip, string token) : this(new MiioTransport(ip, token)) { }

    /// <summary>Creates a device with the supplied connection settings, including its initial miIO.info request in 3.x. From 4.0, network requests are deferred until needed.</summary>
    public XiaomiSmartPlug2Euro(MiioDeviceOptions options) : this(ConnectionOptions.CreateMiio(options)) { }

    internal XiaomiSmartPlug2Euro(IMiioTransport transport) : base("", transport) {}


    /// <inheritdoc cref="GetPowerStateAsync"/>
    public async Task<bool> GetPowerStateAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(2, 1, bool.Parse, cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <inheritdoc cref="TurnOnAsync"/>
    public async Task TurnOnAsync(CancellationToken cancellationToken = default) => await SetMiotPropertyAsync(2, 1, true, cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <inheritdoc cref="TurnOffAsync"/>
    public async Task TurnOffAsync(CancellationToken cancellationToken = default) => await SetMiotPropertyAsync(2, 1, false, cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <inheritdoc cref="TogglePowerAsync"/>
    public async Task TogglePowerAsync(CancellationToken cancellationToken = default) => await CallMiotActionAsync(2, 1, cancellationToken).ConfigureAwait(false);



    /// <inheritdoc cref="GetDefaultPowerOnStateAsync"/>
    public async Task<PowerOnState> GetDefaultPowerOnStateAsync(CancellationToken cancellationToken = default) => (PowerOnState)await ReadMiotValueAsync(2, 2, value => byte.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <inheritdoc cref="SetDefaultPowerOnStateAsync"/>
    public async Task SetDefaultPowerOnStateAsync(PowerOnState value, CancellationToken cancellationToken = default)
    {
        await SetMiotPropertyAsync(2, 2, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }



    /// <inheritdoc cref="GetDeviceFaultStateAsync"/>
    public async Task<FaultStateValue> GetDeviceFaultStateAsync(CancellationToken cancellationToken = default) => (FaultStateValue)await ReadMiotValueAsync(2, 3, value => byte.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);



    /// <inheritdoc cref="GetChargingProtectionEnabledAsync"/>
    public async Task<bool> GetChargingProtectionEnabledAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(4, 1, bool.Parse, cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <inheritdoc cref="SetChargingProtectionEnabledAsync"/>
    public async Task SetChargingProtectionEnabledAsync(bool value, CancellationToken cancellationToken = default)
    {
        await SetMiotPropertyAsync(4, 1, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }



    /// <inheritdoc cref="GetChargingProtectionPowerThresholdAsync"/>
    public async Task<ushort> GetChargingProtectionPowerThresholdAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(4, 2, value => ushort.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <inheritdoc cref="SetChargingProtectionPowerThresholdAsync"/>
    public async Task SetChargingProtectionPowerThresholdAsync(ushort value, CancellationToken cancellationToken = default)
    {
        if(value < 2 || value > 1200) throw new ArgumentOutOfRangeException(nameof(value), value, "Threshold should be in range 2 - 1200");

        await SetMiotPropertyAsync(4, 2, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }



    /// <inheritdoc cref="GetChargingProtectionTimeAsync"/>
    public async Task<ushort> GetChargingProtectionTimeAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(4, 3, value => ushort.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <inheritdoc cref="SetChargingProtectionTimeAsync"/>
    public async Task SetChargingProtectionTimeAsync(ushort value, CancellationToken cancellationToken = default)
    {
        if(value < 1 || value > 300) throw new ArgumentOutOfRangeException(nameof(value), value, "Time should be in range 1 - 300 minutes");
        await SetMiotPropertyAsync(4, 3, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }



    /// <inheritdoc cref="GetCyclingEnabledAsync"/>
    public async Task<bool> GetCyclingEnabledAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(5, 1, bool.Parse, cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <inheritdoc cref="SetCyclingEnabledAsync"/>
    public async Task SetCyclingEnabledAsync(bool value, CancellationToken cancellationToken = default)
    {
        await SetMiotPropertyAsync(5, 1, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }



    /// <inheritdoc cref="GetCycleDataAsync"/>
    public async Task<(ushort minutesOn, ushort minutesOff, CycleState cycleState, byte cyclesCount)> GetCycleDataAsync(CancellationToken cancellationToken = default)
    {
        var chunks = (await GetMiotPropertyAsync(5, 2, cancellationToken: cancellationToken).ConfigureAwait(false)).Split(';');
        const string operation = "Unable to read cycle data (5/2)";
        if (chunks.Length != 4) throw new InvalidOperationException($"{operation}: expected four semicolon-separated values.");
        return MiioResponseReader.ConvertValue(() => (
            ushort.Parse(chunks[0], System.Globalization.CultureInfo.InvariantCulture),
            ushort.Parse(chunks[1], System.Globalization.CultureInfo.InvariantCulture),
            (CycleState)int.Parse(chunks[2], System.Globalization.CultureInfo.InvariantCulture),
            byte.Parse(chunks[3], System.Globalization.CultureInfo.InvariantCulture)), operation);
    }

    /// <inheritdoc cref="SetCycleDataAsync"/>
    public async Task SetCycleDataAsync((ushort minutesOn, ushort minutesOff, CycleState cycleState, byte cyclesCount) value, CancellationToken cancellationToken = default)
    {
        ValidateEnum(value.cycleState, nameof(value));
        if (value.minutesOn < 1 || value.minutesOn > 1439) throw new ArgumentOutOfRangeException(nameof(value), value, "Minutes on should be in range 1 - 1439");
        if (value.minutesOff < 1 || value.minutesOff > 1439) throw new ArgumentOutOfRangeException(nameof(value), value, "Minutes off should be in range 1 - 1439");
        if (value.cyclesCount > 10) throw new ArgumentOutOfRangeException(nameof(value), value, "Cycle count should be in range 0 - 10");

        var str = $"{value.minutesOn};{value.minutesOff};{(byte)value.cycleState};{value.cyclesCount}";
        await SetMiotPropertyAsync(5, 2, string.Empty, str, cancellationToken: cancellationToken).ConfigureAwait(false);
    }



    /// <inheritdoc cref="GetPhysicalControlBlockedAsync"/>
    public async Task<bool> GetPhysicalControlBlockedAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(7, 1, bool.Parse, cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <inheritdoc cref="SetPhysicalControlBlockedAsync"/>
    public async Task SetPhysicalControlBlockedAsync(bool value, CancellationToken cancellationToken = default)
    {
        await SetMiotPropertyAsync(7, 1, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }



    /// <inheritdoc cref="GetMaxPowerLimitEnabledAsync"/>
    public async Task<bool> GetMaxPowerLimitEnabledAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(9, 1, bool.Parse, cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <inheritdoc cref="SetMaxPowerLimitEnabledAsync"/>
    public async Task SetMaxPowerLimitEnabledAsync(bool value, CancellationToken cancellationToken = default)
    {
        await SetMiotPropertyAsync(9, 1, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }



    /// <inheritdoc cref="GetMaxPowerThresholdAsync"/>
    public async Task<ushort> GetMaxPowerThresholdAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(9, 2, value => ushort.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <inheritdoc cref="SetMaxPowerThresholdAsync"/>
    public async Task SetMaxPowerThresholdAsync(ushort value, CancellationToken cancellationToken = default)
    {
        if(value % 100 != 0) throw new ArgumentOutOfRangeException(nameof(value), value, "Threshold must be a multiple of 100");
        if(value < 300 || value > 3600) throw new ArgumentOutOfRangeException(nameof(value), value, "Threshold should be in range 300 - 3600");

        await SetMiotPropertyAsync(9, 2, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }


    /// <inheritdoc cref="GetCurrentElectricPowerAsync"/>
    public async Task<ushort> GetCurrentElectricPowerAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(11, 2, value => ushort.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);



    /// <inheritdoc cref="GetLedEnabledAsync"/>
    public async Task<bool> GetLedEnabledAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(13, 1, bool.Parse, cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <inheritdoc cref="SetLedEnabledAsync"/>
    public async Task SetLedEnabledAsync(bool value, CancellationToken cancellationToken = default)
    {
        await SetMiotPropertyAsync(13, 1, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    //WARNING: Delay functions not implemented according to spec !
    // Because on this version of firmware 1.0.6@ESP32C3
    // They don't work :(
    public override string ToString() => GetDeviceInfo(MARKET_MODEL, MODEL);
}
