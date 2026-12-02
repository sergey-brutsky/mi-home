using MiHomeLib.MiioDevices.Internal;
using System.Threading;
using System.Threading.Tasks;
// Partial support for this device has been implemented on top of https://home.miot-spec.com/spec/chuangmi.plug.212a01
// Your contributions are appreciated
using System;

namespace MiHomeLib.MiioDevices;

public sealed class MijiaSmartSocket2China : MiotGenericDevice
{
    public const string MARKET_MODEL = "ZNCZ07CM";
    public const string MODEL = "chuangmi.plug.212a01";

    public MijiaSmartSocket2China(string ip, string token) : this(new MiioTransport(ip, token)) { }

    /// <summary>Creates a device with the supplied connection settings, including its initial miIO.info request in 3.x. From 4.0, network requests are deferred until needed.</summary>
    public MijiaSmartSocket2China(MiioDeviceOptions options) : this(ConnectionOptions.CreateMiio(options)) { }

    internal MijiaSmartSocket2China(IMiioTransport transport) : base("", transport)
    {}


    /// <inheritdoc cref="GetPowerStateAsync"/>
    public async Task<bool> GetPowerStateAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(2, 1, bool.Parse, cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <inheritdoc cref="TurnOnAsync"/>
    public async Task TurnOnAsync(CancellationToken cancellationToken = default) => await SetMiotPropertyAsync(2, 1, true, cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <inheritdoc cref="TurnOffAsync"/>
    public async Task TurnOffAsync(CancellationToken cancellationToken = default) => await SetMiotPropertyAsync(2, 1, false, cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <inheritdoc cref="TogglePowerAsync"/>
    public async Task TogglePowerAsync(CancellationToken cancellationToken = default) => await SetMiotPropertyOnceAsync(4, 6, true, cancellationToken: cancellationToken).ConfigureAwait(false);
    


    /// <inheritdoc cref="GetLedEnabledAsync"/>
    public async Task<bool> GetLedEnabledAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(3, 1, bool.Parse, cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <inheritdoc cref="SetLedEnabledAsync"/>
    public async Task SetLedEnabledAsync(bool value, CancellationToken cancellationToken = default)
    {
        await SetMiotPropertyAsync(3, 1, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    // Native timer functions are not implemented, because it's super unclear how they work !
    // If you know how they work, please contribute



    /// <inheritdoc cref="GetTemperatureAsync"/>
    public async Task<byte> GetTemperatureAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(2, 6, value => byte.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <inheritdoc cref="GetElectricCurrentAsync"/>
    public async Task<ushort> GetElectricCurrentAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(5, 2, value => ushort.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <inheritdoc cref="GetVoltageAsync"/>
    public async Task<ushort> GetVoltageAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(5, 3, value => ushort.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <inheritdoc cref="GetElectricPowerAsync"/>
    public async Task<float> GetElectricPowerAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(5, 6, value => uint.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false)/100.0f;



    /// <inheritdoc cref="GetOverPowerEnabledAsync"/>
    public async Task<bool> GetOverPowerEnabledAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(7, 1, bool.Parse, cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <inheritdoc cref="SetOverPowerEnabledAsync"/>
    public async Task SetOverPowerEnabledAsync(bool value, CancellationToken cancellationToken = default)
    {
        await SetMiotPropertyAsync(7, 1, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }



    /// <inheritdoc cref="GetOverPowerThresholdAsync"/>
    public async Task<ushort> GetOverPowerThresholdAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(7, 2, value => ushort.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <inheritdoc cref="SetOverPowerThresholdAsync"/>
    public async Task SetOverPowerThresholdAsync(ushort value, CancellationToken cancellationToken = default)
    {
        if (value > 65525) throw new ArgumentOutOfRangeException(nameof(value), value, "Over power threshold should be in range 0 - 65525");
        await SetMiotPropertyAsync(7, 2, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public override string ToString() => GetDeviceInfo(MARKET_MODEL, MODEL);
}
