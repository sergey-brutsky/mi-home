## 4.0.1

This release changes timing only; the public API is unchanged.

- MQTT gateways no longer occupy a thread-pool thread while connecting and sending. Opening the connection, the CONNECT/CONNACK and SUBSCRIBE/SUBACK handshake, publishes and acknowledgements are awaited end to end.
- A `CancellationToken` passed to an MQTT device command now also cancels waiting for the gateway connection and the write, not just the work before it.
- Internal cleanup: one asynchronous device-discovery interface replaces the synchronous and asynchronous pair.

## 4.0.0

This is a breaking changes release. Review the release notes and migration guide before upgrading.

- Removed the synchronous API and every other member marked obsolete in 3.5.0. Use the asynchronous methods and the typed replacements (`LeftChannel`/`RightChannel`, `Contact`, `LightState`, `MotionDateUtc`, `GetInfoAsync`).
- Device and gateway constructors no longer access the network. Configure them with `MiioDeviceOptions`, `Gateway2Options` or `MqttGatewayOptions`, open the connection with `ConnectAsync`/`DiscoverDevicesAsync` and read miIO information with `GetInfoAsync`.
- `ToString()` makes no network requests: `XiaomiAirHumidifierV1` and `XiaomiRobotVacuumCleanerV1` describe only the model and address; read the state with `GetStatusAsync`.
- Events that reported a value now receive `ValueChange<T>` with `Previous`, `Current` and `TimestampUtc`. Event names and raising conditions are unchanged.
- Every asynchronous method accepts an optional `CancellationToken`.
- Inheritance is closed except for `MiotGenericDevice`, the supported base class for custom MIoT devices. Transport and discovery types are internal.
- `GetDevices()` returns `IReadOnlyList<GatewaySubDeviceBase>`, and the library is annotated for nullable reference types.

Supported targets: .NET Standard 2.0, .NET Framework 4.6.1 and 4.6.2, and .NET 10.

Release notes and breaking changes: https://github.com/sergey-brutsky/mi-home/wiki/Release-Notes-4.0
Migration guide: https://github.com/sergey-brutsky/mi-home/wiki/Migration-4.0
Gateway setup guide: https://github.com/sergey-brutsky/mi-home/wiki/Gateway-Setup
Worker Service guide: https://github.com/sergey-brutsky/mi-home/wiki/Worker-Service
