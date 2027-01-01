using MiHomeLib.MiioDevices.Internal;
// MIoT specification https://home.miot-spec.com/spec/zhimi.airp.rma3
using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace MiHomeLib.MiioDevices;

/// <summary>Fault states reported by the purifier.</summary>
public enum FaultState
{
    /// <summary>No fault is reported.</summary>
    NoFaults = 0,
    /// <summary>Motor fault.</summary>
    Motor = 2,
    /// <summary>PM2.5 sensor fault.</summary>
    Pm25Sensor = 3
}
/// <summary>Operating modes supported by the purifier.</summary>
public enum OperationMode
{
    /// <summary>Automatic mode.</summary>
    Auto = 0,
    /// <summary>Sleep mode.</summary>
    Sleep = 1,
    /// <summary>Favorite mode.</summary>
    Favorite = 2
}
/// <summary>Brightness levels supported by the purifier display.</summary>
public enum ScreenBrightness
{
    /// <summary>Display off.</summary>
    Off = 0,
    /// <summary>Bright display.</summary>
    Bright = 1,
    /// <summary>Maximum display brightness.</summary>
    Brightest = 2
}
/// <summary>Air quality categories reported by the purifier.</summary>
public enum AirQuality
{
    /// <summary>Excellent air quality.</summary>
    Excellent = 0,
    /// <summary>Good air quality.</summary>
    Good = 1,
    /// <summary>Moderate air quality.</summary>
    Moderate = 2,
    /// <summary>Poor air quality.</summary>
    Poor = 3,
    /// <summary>Heavy pollution.</summary>
    HeavyPollution = 4,
    /// <summary>Hazardous air quality.</summary>
    Hazardous = 5
}

/// <summary>Xiaomi Smart Air Purifier 4 Lite controlled over MIoT.</summary>
public sealed class XiaomiSmartAirPurifier4Lite : MiotGenericDevice
{
    #region Types and snapshots

    /// <summary>Current power, operation, environment and motor readings. PM2.5 is in micrograms per cubic metre, temperature in degrees Celsius.</summary>
    public sealed record DeviceStatus(bool IsTurnedOn, FaultState DeviceFaultState, OperationMode Mode,
        byte Humidity, ushort Pm25Density, float Temperature, AirQuality AirQuality, ushort MotorSpeedRpm);

    /// <summary>Current operation mode, sound, display, child lock and favorite-mode fan level.</summary>
    public sealed record DeviceSettings(OperationMode Mode, bool BuzzerEnabled, ScreenBrightness ScreenBrightness,
        bool ChildLockEnabled, byte FanLevel);

    /// <summary>Remaining filter life in percent, used time in hours and remaining time in days.</summary>
    public sealed record FilterInfo(byte LifePercent, ushort UsedHours, ushort RemainingDays);

    /// <summary>Raw device-information service values. Firmware may return placeholders such as "hello". DeviceId is property 1/3, SerialNumber is property 1/5.</summary>
    public sealed record DeviceInformation(string Manufacturer, string Model, string DeviceId,
        string FirmwareRevision, string SerialNumber);

    #endregion

    #region Constants and construction

    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "AC-M17-SC";
    /// <summary>Model ID reported by the device.</summary>
    public const string MODEL = "zhimi.airp.rma3";

    /// <summary>Creates a device with the specified IP address and miIO token.</summary>
    public XiaomiSmartAirPurifier4Lite(string ip, string token) : this(new MiioTransport(ip, token)) { }

    /// <summary>Creates a device with the supplied connection settings. The constructor makes no network requests; the connection is made by the first call that needs it.</summary>
    public XiaomiSmartAirPurifier4Lite(MiioDeviceOptions options) : this(ConnectionOptions.CreateMiio(options)) { }

    internal XiaomiSmartAirPurifier4Lite(IMiioTransport transport) : base("", transport) {}

    #endregion

    #region Reading snapshots


    /// <summary>Reads the power, fault state, mode, humidity, PM2.5 density, temperature, air quality and motor speed in one request.</summary>
    public async Task<DeviceStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var values = await GetMiotPropertiesAsync([(2, 1), (2, 2), (2, 4), (3, 1),
            (3, 4), (3, 7), (3, 8), (9, 1)], cancellationToken: cancellationToken).ConfigureAwait(false);
        return MiioResponseReader.ConvertValue(() => new DeviceStatus(bool.Parse(values[0]),
            (FaultState)byte.Parse(values[1], CultureInfo.InvariantCulture),
            (OperationMode)byte.Parse(values[2], CultureInfo.InvariantCulture),
            byte.Parse(values[3], CultureInfo.InvariantCulture), ushort.Parse(values[4], CultureInfo.InvariantCulture),
            float.Parse(values[5], CultureInfo.InvariantCulture), (AirQuality)byte.Parse(values[6], CultureInfo.InvariantCulture),
            ushort.Parse(values[7], CultureInfo.InvariantCulture)), "Unable to read Air Purifier 4 Lite status");
    }


    /// <summary>Reads the mode, buzzer, screen brightness, child lock and fan level in one request.</summary>
    public async Task<DeviceSettings> GetSettingsAsync(CancellationToken cancellationToken = default)
    {
        var values = await GetMiotPropertiesAsync([(2, 4), (6, 1), (7, 2), (8, 1), (11, 1)], cancellationToken: cancellationToken).ConfigureAwait(false);
        return MiioResponseReader.ConvertValue(() => new DeviceSettings(
            (OperationMode)byte.Parse(values[0], CultureInfo.InvariantCulture), bool.Parse(values[1]),
            (ScreenBrightness)byte.Parse(values[2], CultureInfo.InvariantCulture), bool.Parse(values[3]),
            byte.Parse(values[4], CultureInfo.InvariantCulture)), "Unable to read Air Purifier 4 Lite settings");
    }


    /// <summary>Reads the filter life in percent, its used hours and its remaining days in one request.</summary>
    public async Task<FilterInfo> GetFilterInfoAsync(CancellationToken cancellationToken = default)
    {
        var values = await GetMiotPropertiesAsync([(4, 1), (4, 3), (4, 4)], cancellationToken: cancellationToken).ConfigureAwait(false);
        return MiioResponseReader.ConvertValue(() => new FilterInfo(byte.Parse(values[0], CultureInfo.InvariantCulture),
            ushort.Parse(values[1], CultureInfo.InvariantCulture), ushort.Parse(values[2], CultureInfo.InvariantCulture)),
            "Unable to read Air Purifier 4 Lite filter info");
    }


    /// <summary>Reads the manufacturer, model, device id, firmware revision and serial number.</summary>
    public async Task<DeviceInformation> GetDeviceInformationAsync(CancellationToken cancellationToken = default)
    {
        var values = await GetMiotPropertiesAsync([(1, 1), (1, 2), (1, 3), (1, 4), (1, 5)], cancellationToken: cancellationToken).ConfigureAwait(false);
        return new DeviceInformation(values[0], values[1], values[2], values[3], values[4]);
    }

    #endregion

    #region Power and operation mode


    /// <summary>Reads whether the purifier is on.</summary>
    public async Task<bool> GetPowerStateAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(2, 1, bool.Parse, cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Turns the purifier on.</summary>
    public async Task TurnOnAsync(CancellationToken cancellationToken = default) => await SetMiotPropertyAsync(2, 1, true, cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Turns the purifier off.</summary>
    public async Task TurnOffAsync(CancellationToken cancellationToken = default) => await SetMiotPropertyAsync(2, 1, false, cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Toggles the purifier.</summary>
    public async Task TogglePowerAsync(CancellationToken cancellationToken = default) => await CallMiotActionAsync(2, 1, cancellationToken).ConfigureAwait(false);


    /// <summary>Reads the fault state of the purifier.</summary>
    public async Task<FaultState> GetDeviceFaultStateAsync(CancellationToken cancellationToken = default) => (FaultState)await ReadMiotValueAsync(2, 2, value => byte.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);



    /// <summary>Reads the operation mode.</summary>
    public async Task<OperationMode> GetModeAsync(CancellationToken cancellationToken = default) => (OperationMode)await ReadMiotValueAsync(2, 4, value => byte.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <summary>Sets the operation mode.</summary>
    public async Task SetModeAsync(OperationMode value, CancellationToken cancellationToken = default)
    {
        await SetMiotPropertyAsync(2, 4, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    #endregion

    #region Environmental measurements


    /// <summary>Reads the relative humidity.</summary>
    public async Task<byte> GetHumidityAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(3, 1, value => byte.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Reads the PM2.5 density.</summary>
    public async Task<ushort> GetPm25DensityAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(3, 4, value => ushort.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Reads the temperature.</summary>
    public async Task<float> GetTemperatureAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(3, 7, value => float.Parse(value, CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Reads the air quality.</summary>
    public async Task<AirQuality> GetAirQualityAsync(CancellationToken cancellationToken = default) => (AirQuality)await ReadMiotValueAsync(3, 8, value => byte.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);

    #endregion

    #region Filter


    /// <summary>Reads the filter life in percent.</summary>
    public async Task<byte> GetFilterLifeLevelAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(4, 1, value => byte.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Reads how many hours the filter has been used.</summary>
    public async Task<ushort> GetFilterUsedTimeAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(4, 3, value => ushort.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Reads how many days of filter life remain.</summary>
    public async Task<ushort> GetFilterLeftTimeAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(4, 4, value => ushort.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Resets the filter life.</summary>
    public async Task ResetFilterLifeAsync(CancellationToken cancellationToken = default) => await CallMiotActionAsync(4, 1, cancellationToken).ConfigureAwait(false);



    /// <summary>Reads the firmware's debug filter-use counter (9/2), in hours.</summary>
    public async Task<ushort> GetFilterUsedTimeDebugAsync(CancellationToken cancellationToken = default) =>
        await ReadMiotValueAsync(9, 2, value => ushort.Parse(value, CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <summary>Writes the firmware's debug filter-use counter (9/2), from 0 to 3500 hours. Requires hardware verification.</summary>
    public async Task SetFilterUsedTimeDebugAsync(ushort value, CancellationToken cancellationToken = default)
    {
        if (value > 3500) throw new ArgumentOutOfRangeException(nameof(value), value, "Expected 0 to 3500 hours.");
        await SetMiotPropertyAsync(9, 2, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    #endregion

    #region Sound, display and child lock



    /// <summary>Reads whether the buzzer is enabled.</summary>
    public async Task<bool> GetBuzzerEnabledAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(6, 1, bool.Parse, cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <summary>Enables or disables the buzzer.</summary>
    public async Task SetBuzzerEnabledAsync(bool value, CancellationToken cancellationToken = default)
    {
        await SetMiotPropertyAsync(6, 1, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }



    /// <summary>Reads the screen brightness.</summary>
    public async Task<ScreenBrightness> GetScreenBrightnessAsync(CancellationToken cancellationToken = default) => (ScreenBrightness)await ReadMiotValueAsync(7, 2, value => byte.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <summary>Sets the screen brightness.</summary>
    public async Task SetScreenBrightnessAsync(ScreenBrightness value, CancellationToken cancellationToken = default)
    {
        await SetMiotPropertyAsync(7, 2, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }



    /// <summary>Reads whether the child lock is enabled.</summary>
    public async Task<bool> GetChildLockEnabledAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(8, 1, bool.Parse, cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <summary>Enables or disables the child lock.</summary>
    public async Task SetChildLockEnabledAsync(bool value, CancellationToken cancellationToken = default)
    {
        await SetMiotPropertyAsync(8, 1, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    #endregion

    #region Fan and AQI service settings


    /// <summary>Reads the motor speed in revolutions per minute.</summary>
    public async Task<ushort> GetMotorSpeedRpmAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(9, 1, value => ushort.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);



    /// <summary>Reads the fan level.</summary>
    public async Task<byte> GetFanLevelAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(11, 1, value => byte.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <summary>Sets the fan level, 0–14.</summary>
    public async Task SetFanLevelAsync(byte value, CancellationToken cancellationToken = default)
    {
        if (value > 14) throw new ArgumentOutOfRangeException(nameof(value), value, "Fan level should be in range 0 - 14");
        await SetMiotPropertyAsync(11, 1, value, cancellationToken: cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Toggles the operation mode.</summary>
    public async Task ToggleModeAsync(CancellationToken cancellationToken = default) => await CallMiotActionAsync(9, 1, cancellationToken).ConfigureAwait(false);



    /// <summary>Reads the firmware-native AQI update heartbeat value.</summary>
    public async Task<ushort> GetAqiUpdateHeartbeatAsync(CancellationToken cancellationToken = default) =>
        await ReadMiotValueAsync(10, 1, value => ushort.Parse(value, CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <summary>Writes the firmware-native AQI update heartbeat value. Its effect requires hardware verification.</summary>
    public async Task SetAqiUpdateHeartbeatAsync(ushort value, CancellationToken cancellationToken = default) =>
        await SetMiotPropertyAsync(10, 1, value, cancellationToken: cancellationToken).ConfigureAwait(false);

    #endregion

    /// <inheritdoc/>
    public override string ToString() => GetDeviceInfo(MARKET_MODEL, MODEL);
}
