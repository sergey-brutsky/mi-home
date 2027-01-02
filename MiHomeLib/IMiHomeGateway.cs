using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiHomeLib.Devices;

namespace MiHomeLib;

/// <summary>
/// Members shared by <see cref="XiaomiGateway2.XiaomiGateway2"/> and the MQTT gateways. Implemented by the library only:
/// new members can be added in a minor version.
/// </summary>
public interface IMiHomeGateway : IDisposable, IAsyncDisposable
{
    /// <summary>Raised when a new sub-device is added to the gateway.</summary>
    event Func<GatewaySubDeviceBase, Task> OnDeviceDiscoveredAsync;

    /// <summary>
    /// Raised when a repeated discovery finds that the device is no longer paired with the gateway.
    /// The device is disposed after the handlers return.
    /// </summary>
    event Func<GatewaySubDeviceBase, Task> OnDeviceRemovedAsync;

    /// <summary>Raised for every event of every sub-device after it has been discovered.</summary>
    event Func<DeviceEvent, Task> OnDeviceEventAsync;

    /// <summary>Discovers sub-devices, or stops waiting when the supplied token is canceled.</summary>
    Task DiscoverDevicesAsync(CancellationToken cancellationToken = default);

    /// <summary>Sub-devices found so far.</summary>
    IReadOnlyList<GatewaySubDeviceBase> GetDevices();

    /// <summary>The sub-device with this id if it has been found and is of type <typeparamref name="T"/>, otherwise null.</summary>
    T? GetDeviceById<T>(string deviceId) where T : GatewaySubDeviceBase;
}
