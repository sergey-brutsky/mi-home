## 4.3.0

- Door, smoke and Mesh switch capabilities return null until the first report. New HasKnownState property on door, leak, smoke and single Mesh switch devices.
- Gateway 2 reads device states again after an outage. Changed values raise their usual events.
- Repeated Gateway 2 discovery raises events only for changed values.
- New IMiHomeGateway interface shared by Gateway 2 and MQTT gateways.
- New Gateway2Options.LocalAddress selects the network interface for multicast.
- Behavior change: AqaraT1WithNeutral.ToggleStateAsync turns the relay on when its state is unknown (it did nothing before).
- Error codes in exception messages do not depend on the system language.

Supported targets: .NET Standard 2.0, .NET Framework 4.6.1 and 4.6.2, and .NET 10.

Release notes and breaking changes: https://github.com/sergey-brutsky/mi-home/wiki/Release-Notes-4.0
Migration guide: https://github.com/sergey-brutsky/mi-home/wiki/Migration-4.0
Gateway setup guide: https://github.com/sergey-brutsky/mi-home/wiki/Gateway-Setup
Worker Service guide: https://github.com/sergey-brutsky/mi-home/wiki/Worker-Service
