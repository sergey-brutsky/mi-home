using System.Collections.Generic;

namespace MiHomeLib.MqttGateway.Discovery;

internal interface IDevicesDiscoverer
{
    List<BleDeviceInfo> DiscoverBleDevices();
    List<MeshDeviceInfo> DiscoverMeshDevices();
    List<ZigBeeDeviceInfo> DiscoverZigBeeDevices();
}
