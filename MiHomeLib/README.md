## 3.5.0

- Added `GetInfoAsync` and typed miIO information records. The constructor-populated information properties and their legacy types are obsolete.
- Added `LeftChannel`, `RightChannel`, and `LastClick` as replacements for obsolete string statuses.
- Added `Gateway2Options`, `MqttGatewayOptions`, and `MiioDeviceOptions` and shorter gateway constructors. Long gateway constructors are obsolete. Constructors keep their existing connection behavior in 3.x. Version 4.0 will defer network access.
- Marked `GetDeviceByDid`, `DecodeMacAddress`, gateway `SetLoggerFactory`, the legacy `MiotGenericDevice` constructor, and `MotionDate` obsolete. Use `MotionDateUtc` for motion sensors.
- Marked synchronous APIs obsolete (`MIHOME0001` on .NET 5+ and `CS0618` on the other targets). Projects using `TreatWarningsAsErrors` must migrate to async APIs or explicitly allow these warnings during the transition.

Supported targets: .NET Standard 2.0, .NET Framework 4.6.1 and 4.6.2, and .NET 10.

Version 4.0 will remove obsolete APIs. See the [4.0 migration guide](https://github.com/sergey-brutsky/mi-home/wiki/Migration-4.0).

Gateway setup guide: https://github.com/sergey-brutsky/mi-home/wiki/Gateway-Setup
Worker Service guide: https://github.com/sergey-brutsky/mi-home/wiki/Worker-Service
