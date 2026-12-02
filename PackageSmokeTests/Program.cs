using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MiHomeLib;
using MiHomeLib.Devices;
using MiHomeLib.MiioDevices;
using MiHomeLib.XiaomiGateway2;

internal static class Program
{
    // TEST-NET-1, guaranteed not to be reachable: constructing the objects must not touch the network.
    private const string UnreachableIp = "192.0.2.1";
    private const string Token = "00000000000000000000000000000000";

    private static async Task Main()
    {
        using var gateway = new XiaomiGateway2(new Gateway2Options { Ip = UnreachableIp, Token = Token });
        IReadOnlyList<GatewaySubDeviceBase> devices = gateway.GetDevices();
        if (devices.Count != 0)
            throw new InvalidOperationException("A gateway that has not discovered devices returned a non-empty list.");

        using var device = new ProbeDevice(new MiioDeviceOptions { Ip = UnreachableIp, Token = Token });
        await Task.CompletedTask;

        var framework = ((System.Runtime.Versioning.TargetFrameworkAttribute)Attribute.GetCustomAttribute(
            typeof(MiioDevice).Assembly, typeof(System.Runtime.Versioning.TargetFrameworkAttribute))).FrameworkName;
#if NET461
        const string expected = ".NETFramework,Version=v4.6.1";
#elif NET462
        const string expected = ".NETFramework,Version=v4.6.2";
#elif NET8_0
        const string expected = ".NETStandard,Version=v2.0";
#else
        const string expected = ".NETCoreApp,Version=v10.0";
#endif
        if (framework != expected) throw new InvalidOperationException("Unexpected package asset " + framework);
        Console.WriteLine("Package command succeeded using " + framework);
    }

    /// <summary>
    /// The documented custom MIoT extension point: the package must let a consumer derive from it.
    /// </summary>
    private sealed class ProbeDevice(MiioDeviceOptions options) : MiotGenericDevice(options);
}
