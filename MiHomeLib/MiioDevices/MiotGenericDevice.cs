using MiHomeLib.MiioDevices.Internal;
using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using MiHomeLib.Helpers;
using Microsoft.Extensions.Logging;

namespace MiHomeLib.MiioDevices;

/// <summary>
/// Base class for MIoT devices and the only supported extension point: custom devices derive from it and use the
/// protected members below. Everything else in the library is closed for inheritance.
/// </summary>
public abstract class MiotGenericDevice : MiioDevice
{
    private protected readonly string? _did;
    private MiioDeviceInfo? _info;
    private readonly FirstOccurrences _undefinedValues = new();

    /// <summary>Logger that logs under the concrete device type.</summary>
    protected ILogger Logger { get; }

    /// <summary>
    /// Creates a custom MIoT device for the given connection options.
    /// The constructor makes no network requests; the connection is made by the first call that needs it.
    /// </summary>
    /// <param name="options">Connection options of the device.</param>
    // RS0022: MiioDevice exposes no protected members, so this constructor exposes nothing; deriving from
    // MiotGenericDevice is the documented 4.0 extension point.
#pragma warning disable RS0022
    protected MiotGenericDevice(MiioDeviceOptions options)
        : this(null, ConnectionOptions.CreateMiio(options), options!.LoggerFactory)
    {
    }
#pragma warning restore RS0022

    private protected MiotGenericDevice(string? did, IMiioTransport miioTransport, ILoggerFactory? loggerFactory = null)
        : base(miioTransport)
    {
        _did = did;
        Logger = MiHomeLogging.Resolve(loggerFactory).CreateLogger(GetType());
    }

    /// <summary>Requests miIO.info from the device and remembers the answer for the description text.</summary>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    public override async Task<MiioDeviceInfo> GetInfoAsync(CancellationToken cancellationToken = default)
    {
        var info = await base.GetInfoAsync(cancellationToken).ConfigureAwait(false);
        _info = info;
        return info;
    }

    /// <summary>Reads a MIoT property and returns its raw value.</summary>
    /// <param name="siid">Service identifier.</param>
    /// <param name="piid">Property identifier.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    // RS0026: the 4.0 contract keeps the cancellation token optional on both overloads on purpose.
#pragma warning disable RS0026
    protected Task<string> GetPropertyAsync(int siid, int piid, CancellationToken cancellationToken = default) =>
        GetMiotPropertyAsync(siid, piid, null, cancellationToken);

    /// <summary>Reads a MIoT property and converts its raw value.</summary>
    /// <param name="siid">Service identifier.</param>
    /// <param name="piid">Property identifier.</param>
    /// <param name="parse">Converts the raw value reported by the device.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    protected Task<T> GetPropertyAsync<T>(int siid, int piid, Func<string, T> parse, CancellationToken cancellationToken = default) =>
        ReadMiotValueAsync(siid, piid, parse, cancellationToken);
#pragma warning restore RS0026

    /// <summary>Writes a MIoT property.</summary>
    /// <param name="siid">Service identifier.</param>
    /// <param name="piid">Property identifier.</param>
    /// <param name="value">Value to write: primitives, strings, enums, <see cref="JsonNode"/>, and arrays or dictionaries of those.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <exception cref="NotSupportedException">The value cannot be represented as a MIoT parameter.</exception>
    protected Task SetPropertyAsync<T>(int siid, int piid, T value, CancellationToken cancellationToken = default) =>
        SetMiotPropertyCoreAsync(siid, piid, $"set-{siid}-{piid}", value, MiioRetryPolicy.SafeToRepeat, cancellationToken);

    /// <summary>Calls a MIoT action.</summary>
    /// <param name="siid">Service identifier.</param>
    /// <param name="aiid">Action identifier.</param>
    /// <param name="arguments">Arguments: primitives, strings, enums, <see cref="JsonNode"/>, and arrays or dictionaries of those.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <exception cref="NotSupportedException">An argument cannot be represented as a MIoT parameter.</exception>
    protected Task CallActionAsync(int siid, int aiid, IReadOnlyList<object> arguments, CancellationToken cancellationToken = default) =>
        CallMiotActionCoreAsync(siid, aiid, arguments, cancellationToken);

    private protected string GetDeviceInfo(string marketModel, string model)
    {
        var description = $"Model: {marketModel} {model}";
        var info = _info;
        if (info?.FirmwareVersion is null) return description;

        return description +
                $", Uptime: {info.UptimeSeconds} seconds," +
                $" Miio Version: {info.MiioVersion}," +
                $" Mac: {info.Mac}," +
                $" Firmware Version: {info.FirmwareVersion}," +
                $" Hardware: {info.Hardware}," +
                $" SSID: {info.Wifi?.Ssid}," +
                $" BSSID: {info.Wifi?.Bssid}," +
                $" RSSI: {info.Wifi?.Rssi.ToString(CultureInfo.InvariantCulture)}," +
                $" Freq: {info.Wifi?.Frequency}," +
                $" Ip: {info.Network?.Ip}," +
                $" Mask: {info.Network?.Mask}," +
                $" Gateway: {info.Network?.Gateway}";
    }

    private protected async Task<string> GetMiotPropertyAsync(int siid, int piid, string? did = null, CancellationToken cancellationToken = default)
    {
        var properties = await GetMiotPropertiesAsync([(siid, piid, did ?? $"{siid}-{piid}")], cancellationToken).ConfigureAwait(false);
        return properties[0];
    }

    private protected async Task<T> ReadMiotValueAsync<T>(int siid, int piid, Func<string, T> parse, CancellationToken cancellationToken = default)
    {
        var value = await GetMiotPropertyAsync(siid, piid, null, cancellationToken).ConfigureAwait(false);
        return MiioResponseReader.ConvertValue(() => parse(value), $"Unable to read MI-spec property {siid}/{piid}");
    }

    private protected async Task<T> ReadMiotValueAsync<T>(int siid, int piid, string? did, Func<string, T> parse,
        CancellationToken cancellationToken)
    {
        var value = await GetMiotPropertyAsync(siid, piid, did, cancellationToken).ConfigureAwait(false);
        return MiioResponseReader.ConvertValue(() => parse(value),
            $"Unable to read MI-spec property {siid}/{piid} (received '{value}')");
    }

    private protected T WarnIfUndefined<T>(T value, int siid, int piid) where T : struct, Enum
    {
        if (!Enum.IsDefined(typeof(T), value))
            Logger.Log(_undefinedValues.LevelFor($"{siid}/{piid}={value}"),
                "The device reported value {Value} for MI-spec property {Siid}/{Piid}; {Type} does not define it.",
                value, siid, piid, typeof(T).Name);
        return value;
    }

    private protected Task<string[]> GetMiotPropertiesAsync((int siid, int piid)[] arr, CancellationToken cancellationToken = default) =>
        GetMiotPropertiesAsync(arr.Select(x => (x.siid, x.piid, $"{x.siid}-{x.piid}")).ToArray(), cancellationToken);

    private protected async Task<string[]> GetMiotPropertiesAsync((int siid, int piid, string did)[] arr, CancellationToken cancellationToken = default)
    {
        object[] properties = [.. arr.Select(x => new MiotReadProperty(x.did, x.siid, x.piid))];

        var requested = string.Join(", ", arr.Select(x => $"{x.siid}/{x.piid} ({x.did})"));
        var response = await RequestArrayAsync("get_properties", cancellationToken, properties).ConfigureAwait(false);
        using var document = MiioResponseReader.Parse(response, $"Cannot read MI-spec properties {requested}");
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException($"Cannot read MI-spec properties {requested}: gateway returned no result array.");

        var byDid = result.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.Object && item.TryGetProperty("did", out var did) && did.ValueKind == JsonValueKind.String)
            .ToLookup(item => item.GetProperty("did").GetString(), StringComparer.Ordinal);
        return arr.Select(property =>
        {
            var matches = byDid[property.did].Where(item =>
                (!item.TryGetProperty("siid", out var siid) || siid.ValueKind == JsonValueKind.Number && siid.TryGetInt32(out var service) && service == property.siid) &&
                (!item.TryGetProperty("piid", out var piid) || piid.ValueKind == JsonValueKind.Number && piid.TryGetInt32(out var identifier) && identifier == property.piid)).ToArray();
            var description = $"{property.siid}/{property.piid} ({property.did})";
            if (matches.Length != 1)
                throw new InvalidOperationException($"Cannot read MI-spec property {description}: expected one matching result.");
            var item = matches[0];
            if (!item.TryGetProperty("code", out var code) || code.ValueKind != JsonValueKind.Number || !code.TryGetInt32(out var status))
                throw new InvalidOperationException($"Cannot read MI-spec property {description}: missing result code.");
            if (status != 0)
                throw new InvalidOperationException(
                    FormattableString.Invariant($"Cannot read MI-spec property {description}: gateway returned code {status}."));
            if (!item.TryGetProperty("value", out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
                throw new InvalidOperationException($"Cannot read MI-spec property {description}: missing value.");
            return value.ToString();
        }).ToArray();
    }

    private protected Task SetMiotPropertyAsync(int siid, int piid, object? value = null, CancellationToken cancellationToken = default) =>
        SetMiotPropertyAsync(siid, piid, $"set-{siid}-{piid}", value, cancellationToken);

    private protected Task SetMiotPropertyAsync(int siid, int piid, string did, object? value = null, CancellationToken cancellationToken = default) =>
        SetMiotPropertyCoreAsync(siid, piid, did, value, MiioRetryPolicy.SafeToRepeat, cancellationToken);

    private protected Task SetMiotPropertyOnceAsync(int siid, int piid, object? value = null, CancellationToken cancellationToken = default) =>
        SetMiotPropertyCoreAsync(siid, piid, $"set-{siid}-{piid}", value, MiioRetryPolicy.DoNotRepeat, cancellationToken);

    private async Task SetMiotPropertyCoreAsync(int siid, int piid, string did, object? value, MiioRetryPolicy retryPolicy, CancellationToken cancellationToken)
    {
        if (value is Enum enumeration && !Enum.IsDefined(enumeration.GetType(), enumeration))
            throw new ArgumentOutOfRangeException(nameof(value), value, "Unknown enum value.");
        var response = await RequestObjectAsync("set_properties", new object[] { new MiotWriteProperty(did, siid, piid, MiioParameters.ToNode(value)) }, retryPolicy, cancellationToken).ConfigureAwait(false);

        var operation = $"Unable to set property {siid}/{piid} for {did}";
        using var document = MiioResponseReader.Parse(response, operation);
        var result = document.RootElement.GetProperty("result");
        if (result.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException($"{operation}: expected result array.");
        var matches = result.EnumerateArray().Where(item => MatchesReply(item, did, siid, "piid", piid)).ToArray();
        if (matches.Length != 1)
            throw new InvalidOperationException($"{operation}: expected one matching result.");
        MiioResponseReader.CheckStatus(matches[0], operation);
    }

    private protected Task CallMiotActionAsync(
        int siid, int aiid, CancellationToken cancellationToken, params object[] args) =>
        CallMiotActionCoreAsync(siid, aiid, args, cancellationToken);

    private async Task CallMiotActionCoreAsync(int siid, int aiid, IReadOnlyList<object> args, CancellationToken cancellationToken)
    {
        var did = $"call-{siid}-{aiid}";
        var response = await RequestObjectAsync("action", new MiotAction(did, siid, aiid, MiioParameters.ToNode(args)), MiioRetry.ForMethod("action"), cancellationToken).ConfigureAwait(false);

        var operation = $"Unable to call action siid: {siid}, aiid: {aiid}" + (string.IsNullOrEmpty(_did) ? string.Empty : $" for {_did}");
        using var document = MiioResponseReader.Parse(response, operation);
        var result = document.RootElement.GetProperty("result");
        if (!MatchesReply(result, did, siid, "aiid", aiid))
            throw new InvalidOperationException($"{operation}: response does not match the requested action.");
        MiioResponseReader.CheckStatus(result, operation);
    }

    // Older firmware may omit identifiers. Validate every identifier that it does return.
    private static bool MatchesReply(JsonElement item, string did, int siid, string member, int iid) =>
        item.ValueKind == JsonValueKind.Object &&
        (!item.TryGetProperty("did", out var id) || id.ValueKind == JsonValueKind.String && id.GetString() == did) &&
        MatchesNumber(item, "siid", siid) && MatchesNumber(item, member, iid);

    private static bool MatchesNumber(JsonElement item, string name, int expected) =>
        !item.TryGetProperty(name, out var value) ||
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number == expected;
}
