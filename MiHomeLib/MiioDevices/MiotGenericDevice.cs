using MiHomeLib.MiioDevices.Internal;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using MiHomeLib.Helpers;

namespace MiHomeLib.MiioDevices;

public class MiotGenericDevice: MiioDevice
{   
    protected readonly string _did;
    private uint _uptimeSeconds;
    private string _miioVersion;
    private string _mac;
    private string _firmwareVersion;
    private string _hardware;
#pragma warning disable CS0618
    private WifiSettings _wifi;
    private NetifSettings _network;
#pragma warning restore CS0618

    [Obsolete("Use GetInfoAsync(). This property is filled by a network request in the constructor and will be removed in 4.0")]
    public uint UptimeSeconds { get => _uptimeSeconds; private set => _uptimeSeconds = value; }
    [Obsolete("Use GetInfoAsync(). This property is filled by a network request in the constructor and will be removed in 4.0")]
    public string MiioVersion { get => _miioVersion; private set => _miioVersion = value; }
    [Obsolete("Use GetInfoAsync(). This property is filled by a network request in the constructor and will be removed in 4.0")]
    public string Mac { get => _mac; private set => _mac = value; }
    [Obsolete("Use GetInfoAsync(). This property is filled by a network request in the constructor and will be removed in 4.0")]
    public string FirmwareVersion { get => _firmwareVersion; private set => _firmwareVersion = value; }
    [Obsolete("Use GetInfoAsync(). This property is filled by a network request in the constructor and will be removed in 4.0")]
    public string Hardware { get => _hardware; private set => _hardware = value; }
    [Obsolete("Use GetInfoAsync(). This property is filled by a network request in the constructor and will be removed in 4.0")]
    public WifiSettings Wifi { get => _wifi; private set => _wifi = value; }
    [Obsolete("Use GetInfoAsync(). This property is filled by a network request in the constructor and will be removed in 4.0")]
    public NetifSettings Network { get => _network; private set => _network = value; }

    [Obsolete("Custom MIoT devices will derive from MiotGenericDevice through MiioDeviceOptions in 4.0")]
    public MiotGenericDevice(string did, IMiioTransport miioTransport, int initialIdExternal)
        : this(did, miioTransport, initialIdExternal, null) { }

    private protected MiotGenericDevice(string did, IMiioTransport miioTransport, int initialIdExternal, Action initializationFailed)
        : base(miioTransport, initialIdExternal)
    {
        try
        {
            _did = did;

            var response = RunSync(() => RequestArrayAsync("miIO.info", string.Empty));

            var info = MiioDeviceInfo.Parse(response);
            _uptimeSeconds = info.UptimeSeconds;
            _miioVersion = info.MiioVersion;
            _mac = info.Mac;
            _firmwareVersion = info.FirmwareVersion;
            _hardware = info.Hardware;
#pragma warning disable CS0618
            _wifi = new WifiSettings
            {
                Ssid = info.Wifi.Ssid,
                Bssid = info.Wifi.Bssid,
                Rssi = info.Wifi.Rssi,
                Freq = info.Wifi.Frequency
            };
            _network = new NetifSettings
            {
                Ip = info.Network.Ip,
                Mask = info.Network.Mask,
                Gateway = info.Network.Gateway
            };
#pragma warning restore CS0618
        }
        catch (Exception failure)
        {
            ResourceCleanup.PreserveFailure(failure, initializationFailed ?? miioTransport.Dispose);
            throw;
        }
    }

    protected string GetDeviceInfo(string marketModel, string model)
    {
        return $"Model: {marketModel} {model}," +
                $" Uptime: {_uptimeSeconds} seconds," +
                $" Miio Version: {_miioVersion}," +
                $" Mac: {_mac}," +
                $" Firmware Version: {_firmwareVersion}," +
                $" Hardware: {_hardware}," +
                $" SSID: {_wifi.Ssid}," +
                $" BSSID: {_wifi.Bssid}," +
                $" RSSI: {_wifi.Rssi}," +
                $" Freq: {_wifi.Freq}," +
                $" Ip: {_network.Ip}," +
                $" Mask: {_network.Mask}," +
                $" Gateway: {_network.Gateway}";
    }

    [Obsolete("Use GetInfoAsync(). This property is filled by a network request in the constructor and will be removed in 4.0")]
    public class WifiSettings
    {
        public string Ssid { get; internal set; }
        public string Bssid { get; internal set; }
        public int Rssi { get; internal set; }
        public int Freq { get; internal set; }
    }
    [Obsolete("Use GetInfoAsync(). This property is filled by a network request in the constructor and will be removed in 4.0")]
    public class NetifSettings
    {
        public string Ip { get; internal set; }
        public string Mask { get; internal set; }
        public string Gateway { get; internal set; }
    }
    [Obsolete("Use GetMiotPropertyAsync. Synchronous methods will be removed in 4.0; from synchronous code call GetMiotPropertyAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    protected string GetMiotProperty(int siid, int piid, string did = null) => RunSync(() => GetMiotPropertyAsync(siid, piid, did));

    [Obsolete("Use GetMiotPropertiesAsync. Synchronous methods will be removed in 4.0; from synchronous code call GetMiotPropertiesAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    protected string[] GetMiotProperties((int siid, int piid)[] arr) => RunSync(() => GetMiotPropertiesAsync(arr));
    [Obsolete("Use GetMiotPropertiesAsync. Synchronous methods will be removed in 4.0; from synchronous code call GetMiotPropertiesAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    protected string[] GetMiotProperties((int siid, int piid, string did)[] arr) => RunSync(() => GetMiotPropertiesAsync(arr));

    private protected async Task<string> GetMiotPropertyAsync(int siid, int piid, string did = null) =>
        (await GetMiotPropertiesAsync([(siid, piid, did ?? $"{siid}-{piid}")]).ConfigureAwait(false))[0];

    private protected async Task<T> ReadMiotValueAsync<T>(int siid, int piid, Func<string, T> parse)
    {
        var value = await GetMiotPropertyAsync(siid, piid).ConfigureAwait(false);
        return MiioResponseReader.ConvertValue(() => parse(value), $"Unable to read MI-spec property {siid}/{piid}");
    }

    private protected Task<string[]> GetMiotPropertiesAsync((int siid, int piid)[] arr) =>
        GetMiotPropertiesAsync(arr.Select(x => (x.siid, x.piid, $"{x.siid}-{x.piid}")).ToArray());

    private protected async Task<string[]> GetMiotPropertiesAsync((int siid, int piid, string did)[] arr)
    {
        object[] properties = [.. arr.Select(x => new MiotReadProperty(x.did, x.siid, x.piid))];

        var requested = string.Join(", ", arr.Select(x => $"{x.siid}/{x.piid} ({x.did})"));
        var response = await RequestArrayAsync("get_properties", properties).ConfigureAwait(false);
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
                throw new InvalidOperationException($"Cannot read MI-spec property {description}: gateway returned code {status}.");
            if (!item.TryGetProperty("value", out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
                throw new InvalidOperationException($"Cannot read MI-spec property {description}: missing value.");
            return value.ToString();
        }).ToArray();
    }

#if NET
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Uses reflection-based JSON serialization for arbitrary external parameters.")]
    [System.Diagnostics.CodeAnalysis.RequiresDynamicCode("Uses reflection-based JSON serialization for arbitrary external parameters.")]
#endif
    [Obsolete("Use SetMiotPropertyAsync. Synchronous methods will be removed in 4.0; from synchronous code call SetMiotPropertyAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    protected void SetMiotProperty(int siid, int piid, object value = null) =>
        RunSync(() => SetMiotPropertyAsync(siid, piid, $"set-{siid}-{piid}", SerializeExternalParameter(value, validateEnum: true)));
#if NET
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Uses reflection-based JSON serialization for arbitrary external parameters.")]
    [System.Diagnostics.CodeAnalysis.RequiresDynamicCode("Uses reflection-based JSON serialization for arbitrary external parameters.")]
#endif
    [Obsolete("Use SetMiotPropertyAsync. Synchronous methods will be removed in 4.0; from synchronous code call SetMiotPropertyAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    protected void SetMiotProperty(int siid, int piid, string did, object value = null) =>
        RunSync(() => SetMiotPropertyAsync(siid, piid, did, SerializeExternalParameter(value, validateEnum: true)));

    private protected Task SetMiotPropertyAsync(int siid, int piid, object value = null) =>
        SetMiotPropertyAsync(siid, piid, $"set-{siid}-{piid}", value);

    private protected Task SetMiotPropertyAsync(int siid, int piid, string did, object value = null) =>
        SetMiotPropertyCoreAsync(siid, piid, did, value, MiioRetryPolicy.SafeToRepeat);

    private protected Task SetMiotPropertyOnceAsync(int siid, int piid, object value = null) =>
        SetMiotPropertyCoreAsync(siid, piid, $"set-{siid}-{piid}", value, MiioRetryPolicy.DoNotRepeat);

    private async Task SetMiotPropertyCoreAsync(int siid, int piid, string did, object value, MiioRetryPolicy retryPolicy)
    {
        if (value is Enum enumeration && !Enum.IsDefined(enumeration.GetType(), enumeration))
            throw new ArgumentOutOfRangeException(nameof(value), value, "Unknown enum value.");
        var response = await RequestObjectAsync("set_properties", new object[] { new MiotWriteProperty(did, siid, piid, MiioParameters.ToNode(value)) }, retryPolicy).ConfigureAwait(false);

        var operation = $"Unable to set property {siid}/{piid} for {did}";
        using var document = MiioResponseReader.Parse(response, operation);
        MiioResponseReader.CheckStatus(MiioResponseReader.First(document.RootElement.GetProperty("result"), operation), operation);
    }
#if NET
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Uses reflection-based JSON serialization for arbitrary external parameters.")]
    [System.Diagnostics.CodeAnalysis.RequiresDynamicCode("Uses reflection-based JSON serialization for arbitrary external parameters.")]
#endif
    [Obsolete("Use CallMiotActionAsync. Synchronous methods will be removed in 4.0; from synchronous code call CallMiotActionAsync().GetAwaiter().GetResult()"
#if NET
        , DiagnosticId = global::MiHomeLib.Helpers.SyncApiObsolete.DiagnosticId, UrlFormat = global::MiHomeLib.Helpers.SyncApiObsolete.UrlFormat
#endif
    )]
    protected void CallMiotAction(int siid, int aiid, params object[] args) => RunSync(() => CallMiotActionAsync(siid, aiid, args is null ? null : args.Select(value => (object)SerializeExternalParameter(value)).ToArray()));

#if NET
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Uses reflection-based JSON serialization for arbitrary external parameters.")]
    [System.Diagnostics.CodeAnalysis.RequiresDynamicCode("Uses reflection-based JSON serialization for arbitrary external parameters.")]
#endif
    private static JsonNode SerializeExternalParameter(object value, bool validateEnum = false)
    {
        if (validateEnum && value is Enum enumeration && !Enum.IsDefined(enumeration.GetType(), enumeration))
            throw new ArgumentOutOfRangeException(nameof(value), value, "Unknown enum value.");
        return JsonSerializer.SerializeToNode(value, MiioJson.Options);
    }

    private protected async Task CallMiotActionAsync(int siid, int aiid, params object[] args)
    {
        var response = await RequestObjectAsync("action", new MiotAction($"call-{siid}-{aiid}", siid, aiid, MiioParameters.ToNode(args))).ConfigureAwait(false);

        var operation = $"Unable to call action siid: {siid}, aiid: {aiid} for {_did}";
        using var document = MiioResponseReader.Parse(response, operation);
        MiioResponseReader.CheckStatus(document.RootElement.GetProperty("result"), operation);
    }
}
