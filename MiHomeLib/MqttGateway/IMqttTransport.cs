using System;
using System.Threading;
using System.Threading.Tasks;

namespace MiHomeLib.MqttGateway;

internal interface IMqttTransport : IDisposable
{
    Task SendMessageAsync(string message, CancellationToken cancellationToken);
    Task PublishAsync(string topic, string message, CancellationToken cancellationToken);
    event Action<string, string> OnMessageReceived;
}
