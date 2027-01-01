## 4.2.0

- After an MQTT outage, the state of Zigbee devices that the gateway can return is read again. Changed values raise their usual events.
- MQTT gateways discover newly paired devices when they send a report after the first discovery. Set MqttGatewayOptions.DiscoverNewDevices to false to turn this off.
- MQTT gateways and Gateway 2 raise OnDeviceRemovedAsync when a repeat discovery confirms that a device is no longer paired.
- Gateway 2 miIO commands for sounds, radio and arming follow the gateway to its new IP address.
- All public members have XML documentation.

Supported targets: .NET Standard 2.0, .NET Framework 4.6.1 and 4.6.2, and .NET 10.

Release notes and breaking changes: https://github.com/sergey-brutsky/mi-home/wiki/Release-Notes-4.0
Migration guide: https://github.com/sergey-brutsky/mi-home/wiki/Migration-4.0
Gateway setup guide: https://github.com/sergey-brutsky/mi-home/wiki/Gateway-Setup
Worker Service guide: https://github.com/sergey-brutsky/mi-home/wiki/Worker-Service
