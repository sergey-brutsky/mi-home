using MiHomeLib.MiioDevices.Internal;
using System.Threading;
using System.Threading.Tasks;
// Partial support for this device has been implemented on top of https://home.miot-spec.com/spec/chuangmi.plug.212a01
// Your contributions are appreciated
using System;

namespace MiHomeLib.MiioDevices;

/// <summary>Mijia Smart Socket 2 for the Chinese market.</summary>
public sealed class MijiaSmartSocket2China : MiotGenericDevice
{
    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "ZNCZ07CM";
    /// <summary>Model ID reported by the device.</summary>
    public const string MODEL = "chuangmi.plug.212a01";

    /// <summary>Creates a device with the specified IP address and miIO token.</summary>
    public MijiaSmartSocket2China(string ip, string token) : this(new MiioTransport(ip, token)) { }

    /// <summary>Creates a device with the supplied connection settings. The constructor makes no network requests; the connection is made by the first call that needs it.</summary>
    public MijiaSmartSocket2China(MiioDeviceOptions options) : this(ConnectionOptions.CreateMiio(options)) { }

    internal MijiaSmartSocket2China(IMiioTransport transport) : base("", transport)
    {}


    /// <summary>Reads whether the socket is on.</summary>
    public async Task<bool> GetPowerStateAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(2, 1, bool.Parse, cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Turns the socket on.</summary>
    public async Task TurnOnAsync(CancellationToken cancellationToken = default) => await SetMiotPropertyAsync(2, 1, true, cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Turns the socket off.</summary>
    public async Task TurnOffAsync(CancellationToken cancellationToken = default) => await SetMiotPropertyAsync(2, 1, false, cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Toggles the socket; the command is sent once and is not repeated on a lost answer.</summary>
    public async Task TogglePowerAsync(CancellationToken cancellationToken = default) => await SetMiotPropertyOnceAsync(4, 6, true, cancellationToken: cancellationToken).ConfigureAwait(false);
    


    /// <summary>Reads whether the LED of the socket is enabled.</summary>
    public async Task<bool> GetLedEnabledAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(3, 1, bool.Parse, cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <summary>Enables or disables the LED of the socket.</summary>
    public async Task SetLedEnabledAsync(bool value, CancellationToken cancellationToken = default)
    {
        await SetMiotPropertyAsync(3, 1, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    // Native timer functions are not implemented, because it's super unclear how they work !
    // If you know how they work, please contribute



    /// <summary>Reads the temperature reported by the socket.</summary>
    public async Task<byte> GetTemperatureAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(2, 6, value => byte.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Reads the electric current reported by the socket.</summary>
    public async Task<ushort> GetElectricCurrentAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(5, 2, value => ushort.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Reads the voltage reported by the socket.</summary>
    public async Task<ushort> GetVoltageAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(5, 3, value => ushort.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Reads the electric power reported by the socket.</summary>
    public async Task<float> GetElectricPowerAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(5, 6, value => uint.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false)/100.0f;



    /// <summary>Reads whether the over-power protection is enabled.</summary>
    public async Task<bool> GetOverPowerEnabledAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(7, 1, bool.Parse, cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <summary>Enables or disables the over-power protection.</summary>
    public async Task SetOverPowerEnabledAsync(bool value, CancellationToken cancellationToken = default)
    {
        await SetMiotPropertyAsync(7, 1, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }



    /// <summary>Reads the over-power protection threshold.</summary>
    public async Task<ushort> GetOverPowerThresholdAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(7, 2, value => ushort.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <summary>Sets the over-power protection threshold, 0–65525.</summary>
    public async Task SetOverPowerThresholdAsync(ushort value, CancellationToken cancellationToken = default)
    {
        if (value > 65525) throw new ArgumentOutOfRangeException(nameof(value), value, "Over power threshold should be in range 0 - 65525");
        await SetMiotPropertyAsync(7, 2, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public override string ToString() => GetDeviceInfo(MARKET_MODEL, MODEL);
}
