using System;
using System.Threading.Tasks;

namespace MiHomeLib.MiioDevices;

internal interface IMiioTransport: IDisposable
{
    public string Ip { get;}
    public string Token { get;}
    Task<string> SendMessageAsync(string msg);
}
