## 4.1.2

- Limit the wait for MQTT reconnection in `ConnectAsync` and `DiscoverDevicesAsync` to the operation timeout. Automatic reconnection continues in the background.
- Prefer the configured IP address when several Gateway 2 devices answer discovery. Set `GatewaySid` to select a specific gateway, especially behind NAT or a VPN.
- Request the Gateway 2 developer key again on the next command if the previous key was rejected. Device commands now honor `CancellationToken` while waiting for the key.
- Resume Gateway 2 UDP reception after temporary network errors.
- Avoid duplicate Gateway 2 read requests while slow `OnDeviceDiscoveredAsync` handlers run. Discovery still waits for the handlers to finish.
- Skip invalid rows in the gateway database so MQTT discovery can find the remaining BLE and Mesh devices.
- Switch an LLKZMK11LM relay channel on when its state is unknown and the channel is toggled.
- Simplify internal code while keeping the public API unchanged.Supported targets: .NET Standard 2.0, .NET Framework 4.6.1 and 4.6.2, and .NET 10.

Release notes and breaking changes: https://github.com/sergey-brutsky/mi-home/wiki/Release-Notes-4.0
Migration guide: https://github.com/sergey-brutsky/mi-home/wiki/Migration-4.0
Gateway setup guide: https://github.com/sergey-brutsky/mi-home/wiki/Gateway-Setup
Worker Service guide: https://github.com/sergey-brutsky/mi-home/wiki/Worker-Service
