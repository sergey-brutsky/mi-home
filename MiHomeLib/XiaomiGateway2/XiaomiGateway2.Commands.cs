using System;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiHomeLib.MiioDevices.Internal;

namespace MiHomeLib.XiaomiGateway2;

public partial class XiaomiGateway2
{
    /// <summary>Sets the 16-character LAN developer key for the gateway.</summary>
    public async Task SetDeveloperKeyAsync(string key, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (key is null) throw new ArgumentNullException(nameof(key));
        if (key.Length != 16)
        {
            throw new ArgumentException("Developer key must be exactly 16 characters long", nameof(key));
        }

        using var lockCancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeToken, cancellationToken);
        try
        {
            await _developerKeyLock.WaitAsync(lockCancellation.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && IsDisposed)
        {
            // The gateway was disposed while waiting; the caller did not ask for cancellation.
            throw new ObjectDisposedException(GetType().Name);
        }
        try
        {
            CheckMessage(await RequestArrayAsync("set_lumi_dpf_aes_key", cancellationToken, key).ConfigureAwait(false), "Unable to set developer key");
            _developerKey = key;
        }
        finally { _developerKeyLock.Release(); }
    }

    /// <summary>Reads the LAN developer key from the gateway.</summary>
    public async Task<string> GetDeveloperKeyAsync(CancellationToken cancellationToken = default)
    {
        var response = await RequestArrayAsync("get_lumi_dpf_aes_key", cancellationToken).ConfigureAwait(false);
        return ReadDeveloperKey(response);
    }

    private static string ReadDeveloperKey(string? response)
    {
        const string message = "Unable to get developer key, please set development mode for your gateway according to the gateway setup instructions in the project wiki";
        JsonDocument document;
        try { document = JsonDocument.Parse(response ?? string.Empty); }
        catch (JsonException exception) { throw new InvalidOperationException(message, exception); }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object &&
                !root.TryGetProperty("error", out _) &&
                root.TryGetProperty("result", out var result) &&
                result.ValueKind == JsonValueKind.Array && result.GetArrayLength() > 0 &&
                result[0].ValueKind == JsonValueKind.String && result[0].GetString() is { Length: > 0 } key)
                return key;
        }
        throw new InvalidOperationException(message);
    }

    /// <summary>Turns on the night light with the specified RGB color and a brightness from 0 to 100.</summary>
    public async Task EnableNightLightAsync(byte r, byte g, byte b, int brightness, CancellationToken cancellationToken = default)
    {
        await SetLightAsync("set_night_light_rgb", r, g, b, brightness, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Turns off the night light.</summary>
    public async Task DisableNightLightAsync(CancellationToken cancellationToken = default)
    {
        await SetLightAsync("set_night_light_rgb", 0, 0, 0, 0, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Turns on the main light with the specified RGB color and a brightness from 0 to 100.</summary>
    public async Task EnableLightAsync(byte r, byte g, byte b, int brightness, CancellationToken cancellationToken = default)
    {
        await SetLightAsync("set_rgb", r, g, b, brightness, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Turns off the main light.</summary>
    public async Task DisableLightAsync(CancellationToken cancellationToken = default)
    {
        await SetLightAsync("set_rgb", 0, 0, 0, 0, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    private async Task SetLightAsync(
        string dayOrNight, byte r, byte g, byte b, int brightness, CancellationToken cancellationToken = default)
    {
        if (brightness < 0 || brightness > 100) throw new ArgumentOutOfRangeException(nameof(brightness), brightness, "Brightness must be in range 0 - 100");

        var rgb = (uint)brightness << 24 | (uint)r << 16 | (uint)g << 8 | b;

        CheckMessage(await RequestArrayAsync(dayOrNight, cancellationToken, rgb, brightness).ConfigureAwait(false), $"Unable to send command '{dayOrNight}' with {rgb} and {brightness}");
    }

    /// <summary>Plays the selected gateway sound at a volume from 0 to 100.</summary>
    public async Task PlaySoundAsync(Sound sound, int volume, CancellationToken cancellationToken = default)
    {
        if (volume < 0 || volume > 100) throw new ArgumentOutOfRangeException(nameof(volume), volume, "Volume must be in range 0-100");
        CheckMessage(await RequestArrayAsync("play_music_new", cancellationToken, ((int)sound).ToString(CultureInfo.InvariantCulture), volume).ConfigureAwait(false), $"Unable to play sound {sound}");
    }

    /// <summary>Stops sound playback.</summary>
    public async Task SoundsOffAsync(CancellationToken cancellationToken = default)
    {
        await PlaySoundAsync(0, 0, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Plays a custom sound with an ID of at least 10001 at a volume from 0 to 100.</summary>
    public async Task PlayCustomSoundAsync(int soundNo, int volume, CancellationToken cancellationToken = default)
    {
        if (soundNo <= 10_000) throw new ArgumentOutOfRangeException(nameof(soundNo), soundNo, "Custom sounds must start from 10001");
        if (volume < 0 || volume > 100) throw new ArgumentOutOfRangeException(nameof(volume), volume, "Volume must be in range 0-100");

        CheckMessage(await RequestArrayAsync("play_music_new", cancellationToken, soundNo.ToString(CultureInfo.InvariantCulture), volume).ConfigureAwait(false), $"Unable to play custom sound {soundNo}");
    }

    /// <summary>Reads whether the gateway is armed.</summary>
    public async Task<bool> IsArmingOnAsync(CancellationToken cancellationToken = default)
    {
        var msg = await RequestArrayAsync("get_arming", cancellationToken, []).ConfigureAwait(false);

        return CheckArmingState(msg);
    }

    private bool CheckArmingState(string msg)
    {
        const string operation = "Unable to get arming state";
        using var document = MiioResponseReader.Parse(msg, operation);
        var first = MiioResponseReader.First(document.RootElement.GetProperty("result"), operation);

        return (first.ValueKind == JsonValueKind.String ? first.GetString() : null) switch
        {
            "on" => true,
            "off" => false,
            _ => throw new InvalidOperationException($"Arming state is unknown, looks like miio protocol error --> '{msg}'")
        };
    }

    /// <summary>Disarms the gateway.</summary>
    public async Task SetArmingOffAsync(CancellationToken cancellationToken = default)
    {
        var result = await RequestArrayAsync("set_arming", cancellationToken, "off").ConfigureAwait(false);
        CheckMessage(result, "Unable to set arming off");
    }

    /// <summary>Arms the gateway.</summary>
    public async Task SetArmingOnAsync(CancellationToken cancellationToken = default)
    {
        var result = await RequestArrayAsync("set_arming", cancellationToken, "on").ConfigureAwait(false);
        CheckMessage(result, "Unable to set arming on");
    }

    /// <summary>Reads the delay in seconds before arming takes effect.</summary>
    public async Task<int> GetArmingWaitTimeAsync(CancellationToken cancellationToken = default)
    {
        var result = await RequestArrayAsync("get_arm_wait_time", cancellationToken, new string[0]).ConfigureAwait(false);
        return GetInteger(result, "Unable to get arming wait time");
    }

    /// <summary>Sets the delay in seconds before arming takes effect.</summary>
    public async Task SetArmingWaitTimeAsync(int seconds, CancellationToken cancellationToken = default)
    {
        if (seconds < 0) throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "Arming wait time must not be negative");
        var result = await RequestArrayAsync("set_arm_wait_time", cancellationToken, seconds).ConfigureAwait(false);
        CheckMessage(result, "Unable to set arming wait time");
    }

    /// <summary>Reads the alarm duration in seconds.</summary>
    public async Task<int> GetArmingOffTimeAsync(CancellationToken cancellationToken = default)
    {
        var result = await RequestArrayAsync("get_device_prop", cancellationToken, "lumi.0", "alarm_time_len").ConfigureAwait(false);
        return GetInteger(result, "Unable to get arming off time");
    }

    /// <summary>Sets the alarm duration in seconds.</summary>
    public async Task SetArmingOffTimeAsync(int seconds, CancellationToken cancellationToken = default)
    {
        if (seconds < 0) throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "Arming off time must not be negative");
        var result = await RequestSidPropAsync("set_device_prop", "lumi.0", "alarm_time_len", seconds, cancellationToken).ConfigureAwait(false);
        CheckMessage(result, "Unable to set arming off time");
    }

    /// <summary>Reads the alarm light duration in seconds.</summary>
    public async Task<int> GetArmingBlinkingTimeAsync(CancellationToken cancellationToken = default)
    {
        var result = await RequestArrayAsync("get_device_prop", cancellationToken, "lumi.0", "en_alarm_light").ConfigureAwait(false);
        return GetInteger(result, "Unable to get arming blinking time");
    }

    /// <summary>Sets the alarm light duration in seconds.</summary>
    public async Task SetArmingBlinkingTimeAsync(int seconds, CancellationToken cancellationToken = default)
    {
        if (seconds < 0) throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "Arming blinking time must not be negative");
        var result = await RequestSidPropAsync("set_device_prop", "lumi.0", "en_alarm_light", seconds, cancellationToken).ConfigureAwait(false);
        CheckMessage(result, "Unable to set arming blinking time");
    }

    /// <summary>Reads the alarm volume.</summary>
    public async Task<int> GetArmingVolumeAsync(CancellationToken cancellationToken = default)
    {
        var result = await RequestArrayAsync("get_alarming_volume", cancellationToken, []).ConfigureAwait(false);
        return GetInteger(result, "Unable to get arming volume level");
    }

    /// <summary>Sets the alarm volume.</summary>
    public async Task SetArmingVolumeAsync(int volume, CancellationToken cancellationToken = default)
    {
        if (volume < 0) throw new ArgumentOutOfRangeException(nameof(volume), volume, "Arming volume must not be negative");
        var result = await RequestArrayAsync("set_alarming_volume", cancellationToken, volume).ConfigureAwait(false);
        CheckMessage(result, "Unable to set arming volume level");
    }

    /// <summary>
    /// Get last time when alarm was triggered unix timestamp
    /// </summary>
    /// <returns>unix timestamp seconds</returns>
    public async Task<int> GetArmingLastTimeTriggeredTimestampAsync(CancellationToken cancellationToken = default)
    {
        var result = await RequestArrayAsync("get_arming_time", cancellationToken, []).ConfigureAwait(false);
        return GetInteger(result, "Unable to get timestamp when arming was triggered");
    }
}
