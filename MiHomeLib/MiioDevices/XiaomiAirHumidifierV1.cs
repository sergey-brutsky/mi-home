using MiHomeLib.MiioDevices.Internal;
using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MiHomeLib.MiioDevices;

/// <summary>SmartMi Air Humidifier CJJSQ01ZM (zhimi.humidifier.v1)</summary>
public sealed class XiaomiAirHumidifierV1 : MiioDevice
{
    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "CJJSQ01ZM";
    /// <summary>Model ID reported by the device.</summary>
    public const string MODEL = "zhimi.humidifier.v1";

    /// <summary>Fan modes supported by the humidifier.</summary>
    public enum Mode
    {
        /// <summary>Silent fan mode.</summary>
        Silent,
        /// <summary>Medium fan mode.</summary>
        Medium,
        /// <summary>High fan mode.</summary>
        High
    };

    /// <summary>Indicator brightness levels accepted by the humidifier.</summary>
    public enum Brightness
    {
        /// <summary>Bright indicator.</summary>
        Bright = 0,
        /// <summary>Dim indicator.</summary>
        Dim = 1,
        /// <summary>Indicator off.</summary>
        Off = 2,
    };

    private readonly Dictionary<string, Mode> _mapMode = new Dictionary<string, Mode>
    {
        { "high", Mode.High},
        { "medium", Mode.Medium},
        { "silent", Mode.Silent},
    };


    /// <summary>Creates a device with the specified IP address and miIO token.</summary>
    public XiaomiAirHumidifierV1(string ip, string token) : base(new MiioTransport(ip, token)) { }

    /// <summary>Creates a device with the supplied connection settings. From 4.0, network requests are deferred until needed.</summary>
    public XiaomiAirHumidifierV1(MiioDeviceOptions options) : base(ConnectionOptions.CreateMiio(options)) { }

    internal XiaomiAirHumidifierV1(IMiioTransport transport) : base(transport) { }

    /// <summary>A snapshot returned by one get_prop request. Temperature is in degrees Celsius.</summary>
    public sealed record DeviceStatus(bool IsTurnedOn, Mode Mode, float Temperature, int Humidity,
        Brightness LedBrightness, bool IsBuzzerOn, bool IsChildLockOn, int TargetHumidity);


    /// <summary>Reads the power, mode, temperature, humidity, LED brightness, buzzer, child lock and target humidity in one request.</summary>
    public async Task<DeviceStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var values = await GetPropsAsync(cancellationToken, "power", "mode", "temp_dec", "humidity", "led_b", "buzzer", "child_lock", "limit_hum").ConfigureAwait(false);
        const string operation = "Unable to read humidifier status";
        int Number(int index, string field) => MiioResponseReader.ConvertValue(
            () => int.Parse(values[index], CultureInfo.InvariantCulture), $"{operation} {field}");
        bool Switch(int index, string field) => values[index] switch
        {
            "on" => true,
            "off" => false,
            _ => throw new InvalidOperationException($"{operation} {field}: expected 'on' or 'off'.")
        };
        if (!_mapMode.TryGetValue(values[1], out var mode))
            throw new InvalidOperationException($"{operation} mode: unknown mode.");
        return new DeviceStatus(Switch(0, "power"), mode, Number(2, "temp_dec") / 10f,
            Number(3, "humidity"), (Brightness)Number(4, "led_b"), Switch(5, "buzzer"),
            Switch(6, "child_lock"), Number(7, "limit_hum"));
    }

    /// <summary>Model and address of the device. Makes no request; use <see cref="GetStatusAsync"/> for the state.</summary>
    public override string ToString() => $"Model: {MARKET_MODEL} {MODEL}, Ip: {_miioTransport.Ip}";



    /// <summary>Reads whether the humidifier is on.</summary>
    public async Task<bool> GetPowerStateAsync(CancellationToken cancellationToken = default)
    {
        return await ReadPropertyValueAsync("power", MiioResponseReader.OnOff, cancellationToken: cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Turns on the humidifier.</summary>
    public async Task TurnOnAsync(CancellationToken cancellationToken = default)
    {
        var response = await RequestArrayAsync("set_power", cancellationToken, "on").ConfigureAwait(false);
        CheckMessage(response, "Unable to power on air humidifier");
    }


    /// <summary>Turns off the humidifier.</summary>
    public async Task TurnOffAsync(CancellationToken cancellationToken = default)
    {
        var response = await RequestArrayAsync("set_power", cancellationToken, "off").ConfigureAwait(false);
        CheckMessage(response, "Unable to power off air humidifier");
    }


    /// <summary>Reads the humidifier's fan mode.</summary>
    public async Task<Mode> GetModeAsync(CancellationToken cancellationToken = default)
    {
        return await ReadPropertyValueAsync("mode", value => _mapMode.TryGetValue(value, out var mode)
            ? mode : throw new FormatException("Unknown humidifier mode."), cancellationToken: cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Sets the humidifier's fan mode.</summary>
    public async Task SetModeAsync(Mode mode, CancellationToken cancellationToken = default)
    {
        ValidateEnum(mode, nameof(mode));
        var response = await RequestArrayAsync("set_mode", cancellationToken, mode.ToString().ToLowerInvariant()).ConfigureAwait(false);
        CheckMessage(response, "Unable to set fan mode of air humidifier");
    }


    /// <summary>Reads the temperature in degrees Celsius.</summary>
    public async Task<float> GetTemperatureAsync(CancellationToken cancellationToken = default)
    {
        return (await ReadPropertyValueAsync("temp_dec", value => int.Parse(value, CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false)) / 10f;
    }


    /// <summary>Reads the humidity reported by the humidifier.</summary>
    public async Task<int> GetHumidityAsync(CancellationToken cancellationToken = default)
    {
        return await ReadPropertyValueAsync("humidity", value => int.Parse(value, CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Reads the brightness setting of the indicator.</summary>
    public async Task<Brightness> GetBrightnessAsync(CancellationToken cancellationToken = default)
    {
        return await ReadPropertyValueAsync("led_b", value => Enum.TryParse<Brightness>(value, out var brightness)
            ? brightness : throw new FormatException("Unknown LED brightness."), cancellationToken: cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Sets the brightness of the indicator.</summary>
    public async Task SetBrightnessAsync(Brightness brightness, CancellationToken cancellationToken = default)
    {
        ValidateEnum(brightness, nameof(brightness));
        var response = await RequestArrayAsync("set_led_b", cancellationToken, brightness).ConfigureAwait(false);
        CheckMessage(response, "Unable to set brightness of air humidifier");
    }


    /// <summary>Reads the configured humidity limit.</summary>
    public async Task<int> GetTargetHumidityAsync(CancellationToken cancellationToken = default)
    {
        return await ReadPropertyValueAsync("limit_hum", value => int.Parse(value, CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Reads whether the buzzer is enabled.</summary>
    public async Task<bool> GetBuzzerEnabledAsync(CancellationToken cancellationToken = default)
    {
        return await ReadPropertyValueAsync("buzzer", MiioResponseReader.OnOff, cancellationToken: cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Enables or disables the buzzer.</summary>
    public async Task SetBuzzerEnabledAsync(bool enabled, CancellationToken cancellationToken = default)
    {
        var response = await RequestArrayAsync("set_buzzer", cancellationToken, enabled ? "on" : "off").ConfigureAwait(false);
        CheckMessage(response, "Unable to set buzzer on air humidifier");
    }


    /// <summary>Reads whether the child lock is enabled.</summary>
    public async Task<bool> GetChildLockEnabledAsync(CancellationToken cancellationToken = default)
    {
        return await ReadPropertyValueAsync("child_lock", MiioResponseReader.OnOff, cancellationToken: cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Enables or disables the child lock.</summary>
    public async Task SetChildLockEnabledAsync(bool enabled, CancellationToken cancellationToken = default)
    {
        var response = await RequestArrayAsync("set_child_lock", cancellationToken, enabled ? "on" : "off").ConfigureAwait(false);
        CheckMessage(response, "Unable to set child lock on air humidifier");
    }
}
