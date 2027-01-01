using MiHomeLib.MiioDevices.Internal;
using System.Threading;
using System.Threading.Tasks;
// Partial support for this device has been implemented on top of https://home.miot-spec.com/spec/cuco.plug.v2eur
// Your contributions are appreciated
using System;

namespace MiHomeLib.MiioDevices;

/// <summary>Xiaomi Smart Plug 2 for the European market.</summary>
public sealed class XiaomiSmartPlug2Euro : MiotGenericDevice
{
    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "ZNCZ302KK";
    /// <summary>Model ID reported by the device.</summary>
    public const string MODEL = "cuco.plug.v2eur";
    /// <summary>Plug states that can be selected for power-on.</summary>
    public enum PowerOnState
    {
        /// <summary>Restore the preceding power state.</summary>
        RestoreLast = 0,
        /// <summary>Turn the plug on at power-on.</summary>
        TurnOnPower = 1,
        /// <summary>Keep the plug off at power-on.</summary>
        TurnOffPower = 2
    }
    /// <summary>Plug states that can be selected for the power cycle.</summary>
    public enum CycleState
    {
        /// <summary>Turn the plug off.</summary>
        TurnOff = 0,
        /// <summary>Turn the plug on.</summary>
        TurnOn = 1,
        /// <summary>Restore the preceding power state.</summary>
        RestoreLast = 2
    }
    /// <summary>Fault states reported by the plug.</summary>
    public enum FaultStateValue
    {
        /// <summary>No fault is reported.</summary>
        NoFaults = 0,
        /// <summary>The plug reports overheating.</summary>
        OverTemperature = 1,
        /// <summary>The plug reports an overload.</summary>
        Overloaded = 2
    } 
    /// <summary>Creates a device with the specified IP address and miIO token.</summary>
    public XiaomiSmartPlug2Euro(string ip, string token) : this(new MiioTransport(ip, token)) { }

    /// <summary>Creates a device with the supplied connection settings. The constructor makes no network requests; the connection is made by the first call that needs it.</summary>
    public XiaomiSmartPlug2Euro(MiioDeviceOptions options) : this(ConnectionOptions.CreateMiio(options)) { }

    internal XiaomiSmartPlug2Euro(IMiioTransport transport) : base("", transport) {}


    /// <summary>Reads whether the plug is on.</summary>
    public async Task<bool> GetPowerStateAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(2, 1, bool.Parse, cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Turns the plug on.</summary>
    public async Task TurnOnAsync(CancellationToken cancellationToken = default) => await SetMiotPropertyAsync(2, 1, true, cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Turns the plug off.</summary>
    public async Task TurnOffAsync(CancellationToken cancellationToken = default) => await SetMiotPropertyAsync(2, 1, false, cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Toggles the plug.</summary>
    public async Task TogglePowerAsync(CancellationToken cancellationToken = default) => await CallMiotActionAsync(2, 1, cancellationToken).ConfigureAwait(false);



    /// <summary>Reads which state the plug takes after a power failure.</summary>
    public async Task<PowerOnState> GetDefaultPowerOnStateAsync(CancellationToken cancellationToken = default) => (PowerOnState)await ReadMiotValueAsync(2, 2, value => byte.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <summary>Sets which state the plug takes after a power failure.</summary>
    public async Task SetDefaultPowerOnStateAsync(PowerOnState value, CancellationToken cancellationToken = default)
    {
        await SetMiotPropertyAsync(2, 2, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }



    /// <summary>Reads the fault state of the plug.</summary>
    public async Task<FaultStateValue> GetDeviceFaultStateAsync(CancellationToken cancellationToken = default) => (FaultStateValue)await ReadMiotValueAsync(2, 3, value => byte.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);



    /// <summary>Reads whether the charging protection is enabled.</summary>
    public async Task<bool> GetChargingProtectionEnabledAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(4, 1, bool.Parse, cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <summary>Enables or disables the charging protection.</summary>
    public async Task SetChargingProtectionEnabledAsync(bool value, CancellationToken cancellationToken = default)
    {
        await SetMiotPropertyAsync(4, 1, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }



    /// <summary>Reads the power threshold of the charging protection.</summary>
    public async Task<ushort> GetChargingProtectionPowerThresholdAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(4, 2, value => ushort.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <summary>Sets the power threshold of the charging protection, 2–1200.</summary>
    public async Task SetChargingProtectionPowerThresholdAsync(ushort value, CancellationToken cancellationToken = default)
    {
        if(value < 2 || value > 1200) throw new ArgumentOutOfRangeException(nameof(value), value, "Threshold should be in range 2 - 1200");

        await SetMiotPropertyAsync(4, 2, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }



    /// <summary>Reads the time of the charging protection in minutes.</summary>
    public async Task<ushort> GetChargingProtectionTimeAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(4, 3, value => ushort.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <summary>Sets the time of the charging protection, 1–300 minutes.</summary>
    public async Task SetChargingProtectionTimeAsync(ushort value, CancellationToken cancellationToken = default)
    {
        if(value < 1 || value > 300) throw new ArgumentOutOfRangeException(nameof(value), value, "Time should be in range 1 - 300 minutes");
        await SetMiotPropertyAsync(4, 3, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }



    /// <summary>Reads whether the on/off cycle is enabled.</summary>
    public async Task<bool> GetCyclingEnabledAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(5, 1, bool.Parse, cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <summary>Enables or disables the on/off cycle.</summary>
    public async Task SetCyclingEnabledAsync(bool value, CancellationToken cancellationToken = default)
    {
        await SetMiotPropertyAsync(5, 1, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }



    /// <summary>Reads the on/off cycle: minutes on, minutes off, cycle state and number of cycles.</summary>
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

    /// <summary>Sets the on/off cycle: minutes on and minutes off (1–1439 each), cycle state and number of cycles (0–10).</summary>
    public async Task SetCycleDataAsync((ushort minutesOn, ushort minutesOff, CycleState cycleState, byte cyclesCount) value, CancellationToken cancellationToken = default)
    {
        ValidateEnum(value.cycleState, nameof(value));
        if (value.minutesOn < 1 || value.minutesOn > 1439) throw new ArgumentOutOfRangeException(nameof(value), value, "Minutes on should be in range 1 - 1439");
        if (value.minutesOff < 1 || value.minutesOff > 1439) throw new ArgumentOutOfRangeException(nameof(value), value, "Minutes off should be in range 1 - 1439");
        if (value.cyclesCount > 10) throw new ArgumentOutOfRangeException(nameof(value), value, "Cycle count should be in range 0 - 10");

        var str = $"{value.minutesOn};{value.minutesOff};{(byte)value.cycleState};{value.cyclesCount}";
        await SetMiotPropertyAsync(5, 2, string.Empty, str, cancellationToken: cancellationToken).ConfigureAwait(false);
    }



    /// <summary>Reads whether the physical button of the plug is blocked.</summary>
    public async Task<bool> GetPhysicalControlBlockedAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(7, 1, bool.Parse, cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <summary>Blocks or unblocks the physical button of the plug.</summary>
    public async Task SetPhysicalControlBlockedAsync(bool value, CancellationToken cancellationToken = default)
    {
        await SetMiotPropertyAsync(7, 1, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }



    /// <summary>Reads whether the maximum power limit is enabled.</summary>
    public async Task<bool> GetMaxPowerLimitEnabledAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(9, 1, bool.Parse, cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <summary>Enables or disables the maximum power limit.</summary>
    public async Task SetMaxPowerLimitEnabledAsync(bool value, CancellationToken cancellationToken = default)
    {
        await SetMiotPropertyAsync(9, 1, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }



    /// <summary>Reads the maximum power threshold.</summary>
    public async Task<ushort> GetMaxPowerThresholdAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(9, 2, value => ushort.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <summary>Sets the maximum power threshold, 300–3600 in steps of 100.</summary>
    public async Task SetMaxPowerThresholdAsync(ushort value, CancellationToken cancellationToken = default)
    {
        if(value % 100 != 0) throw new ArgumentOutOfRangeException(nameof(value), value, "Threshold must be a multiple of 100");
        if(value < 300 || value > 3600) throw new ArgumentOutOfRangeException(nameof(value), value, "Threshold should be in range 300 - 3600");

        await SetMiotPropertyAsync(9, 2, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Reads the current electric power.</summary>
    public async Task<ushort> GetCurrentElectricPowerAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(11, 2, value => ushort.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);



    /// <summary>Reads whether the LED of the plug is enabled.</summary>
    public async Task<bool> GetLedEnabledAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(13, 1, bool.Parse, cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <summary>Enables or disables the LED of the plug.</summary>
    public async Task SetLedEnabledAsync(bool value, CancellationToken cancellationToken = default)
    {
        await SetMiotPropertyAsync(13, 1, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    //WARNING: Delay functions not implemented according to spec !
    // Because on this version of firmware 1.0.6@ESP32C3
    // They don't work :(
    /// <inheritdoc/>
    public override string ToString() => GetDeviceInfo(MARKET_MODEL, MODEL);
}
