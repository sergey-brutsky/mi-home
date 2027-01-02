using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using MiHomeLib.MiioDevices.Internal;

namespace MiHomeLib;

internal static class ConnectionOptions
{
    internal static MiioTransport CreateMiio(MiioDeviceOptions options)
    {
        if (options is null) throw new ArgumentNullException(nameof(options));
        ValidateAddress(options.Ip, options.Token, nameof(MiioDeviceOptions));
        RequirePositive(options.ResponseTimeout, nameof(options.ResponseTimeout));
        return CreateMiio(options.Ip, options.Token, options.ResponseTimeout);
    }

    internal static MiioTransport CreateMiio(string ip, string token, TimeSpan? timeout, int port = 54321)
    {
        var transport = new MiioTransport(ip, token, port);
        if (timeout.HasValue) transport.ResponseTimeout = timeout.Value;
        return transport;
    }

    internal static Gateway2Options Validate(Gateway2Options options)
    {
        if (options is null) throw new ArgumentNullException(nameof(options));
        ValidateAddress(options.Ip, options.Token, nameof(Gateway2Options));
        if (options.LocalAddress is not null)
            ParseLocalAddress(options.LocalAddress);
        RequirePositive(options.DiscoveryTimeout, nameof(options.DiscoveryTimeout));
        RequirePositive(options.MiioResponseTimeout, nameof(options.MiioResponseTimeout));
        return options;
    }

    internal static MqttGatewayOptions Validate(MqttGatewayOptions options, bool requireDid)
    {
        if (options is null) throw new ArgumentNullException(nameof(options));
        ValidateAddress(options.Ip, options.Token, nameof(MqttGatewayOptions));
        if (requireDid && string.IsNullOrWhiteSpace(options.Did))
            throw new ArgumentException("MqttGatewayOptions.Did is required.", nameof(options.Did));
        if (options.MqttPort is < 1 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(options.MqttPort), "MqttPort must be between 1 and 65535.");
        RequirePositive(options.MiioResponseTimeout, nameof(options.MiioResponseTimeout));
        if (options.ReconnectDelays is { } delays && (delays.Count == 0 || delays.Any(delay => delay <= TimeSpan.Zero)))
            throw new ArgumentException("ReconnectDelays must contain at least one positive delay, and every delay must be positive.", nameof(options.ReconnectDelays));
        return options;
    }

    internal static IPAddress? ParseLocalAddress(string? value)
    {
        if (value is null) return null;
        if (!IPAddress.TryParse(value, out var address) || address.AddressFamily != AddressFamily.InterNetwork)
            throw new ArgumentException("Gateway2Options.LocalAddress must be an IPv4 address.", nameof(Gateway2Options.LocalAddress));
        return address;
    }

    private static void ValidateAddress(string ip, string token, string optionsType)
    {
        if (string.IsNullOrWhiteSpace(ip))
            throw new ArgumentException(optionsType + ".Ip is required.", "Ip");
        if (token is null || token.Length != 32 || !token.All(Uri.IsHexDigit))
            throw new ArgumentException(optionsType + ".Token must contain 32 hexadecimal characters.", "Token");
    }

    private static void RequirePositive(TimeSpan timeout, string name)
    {
        if (timeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(name, name + " must be positive.");
    }
}
