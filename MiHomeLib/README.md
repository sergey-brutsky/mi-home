## 4.1.4

- MQTT gateways: an invalid entry in the Zigbee device list is skipped with a warning, and a device list torn by a concurrent write is downloaded again.
- Reading gateway files over telnet reports a clear error when the gateway does not return base64, and is limited in size (16 million characters) and total time (60 seconds).
- `GetInfoAsync`: fields the device does not report are empty strings or 0 instead of an error.
- Behavior change: calls after `Dispose` of a gateway or miIO device, and calls interrupted by `Dispose`, throw `ObjectDisposedException` instead of `OperationCanceledException`. Cancellation by the caller's token still throws `OperationCanceledException`.
- The Gateway 2 warning about a gateway with another sid names the expected sid.

Supported targets: .NET Standard 2.0, .NET Framework 4.6.1 and 4.6.2, and .NET 10.

Release notes and breaking changes: https://github.com/sergey-brutsky/mi-home/wiki/Release-Notes-4.0
Migration guide: https://github.com/sergey-brutsky/mi-home/wiki/Migration-4.0
Gateway setup guide: https://github.com/sergey-brutsky/mi-home/wiki/Gateway-Setup
Worker Service guide: https://github.com/sergey-brutsky/mi-home/wiki/Worker-Service
