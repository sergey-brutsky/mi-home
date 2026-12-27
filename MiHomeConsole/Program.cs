using System;
using System.Threading;
using System.Threading.Tasks;
using MiHomeLib;
using MiHomeLib.MqttGateway;

namespace MiHomeConsole;
public class Program
{
    public static async Task Main()
    {       
        await RunAsync("ip", "token", "did");   
    }

    public static async Task RunAsync(string ip, string token, string did, CancellationToken cancellationToken = default)
    {
        await using var gateway = new MultimodeGateway(new MqttGatewayOptions { Ip = ip, Token = token, Did = did });
        gateway.OnDeviceDiscoveredAsync += device =>
        {
            Console.WriteLine(device);
            return Task.CompletedTask;
        };
        await gateway.ConnectAsync(cancellationToken);
        await gateway.DiscoverDevicesAsync(cancellationToken);
        Console.ReadLine();
    }
}
