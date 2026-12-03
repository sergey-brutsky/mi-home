namespace MiHomeLib.MqttGateway.Discovery;

internal sealed class ZigBeeDeviceInfo
{
    public ZigBeeDeviceInfo(string did, string model)
    {
        Did = did;
        Model = model;
    }

    public string Did { get; }
    public string Model { get; }
}
