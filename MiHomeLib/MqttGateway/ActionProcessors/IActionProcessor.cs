using System.Text.Json;

namespace MiHomeLib.MqttGateway.ActionProcessors;

internal interface IActionProcessor
{
    string ReadDeviceId(JsonElement message);
    void ProcessMessage(JsonElement json);
}
