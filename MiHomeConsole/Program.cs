using System;
using System.Threading.Tasks;
using MiHomeLib.MqttGateway;

namespace MiHomeConsole;
public class Program
{
    public static async Task Main()
    {       
        await using var gw = new MultimodeGateway("ip", "token");
        {
            gw.OnDeviceDiscoveredAsync += d =>
            {
                Console.WriteLine(d.ToString());
                return Task.CompletedTask;
            };

            await gw.DiscoverDevicesAsync().ConfigureAwait(false);
        }
        Console.ReadLine();
    }
}
