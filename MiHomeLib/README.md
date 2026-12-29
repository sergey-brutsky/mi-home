## 4.1.6

- Gateway 2 filters reports and write errors from other gateways on the same multicast network. Use one instance per gateway and set `Gateway2Options.GatewaySid` to select a specific gateway when several share the network. The discovery fallback for an answer from a different address remains available when no SID is configured.
- Gateway 2 discovery and `GetDeviceIdByIpAsync` retry lost UDP requests within their original timeouts.
- miIO refreshes the handshake before retrying a repeatable request and accepts late replies. A command that cannot be repeated can still time out after the device restarts.
- MQTT discovery skips the remaining initial Zigbee property reads after three consecutive miIO timeouts. Devices are still discovered and update from reports.
- Repeated warnings for unknown commands, topics, action codes and enum values move to Debug. Multicast echoes of Gateway 2 requests no longer count as malformed messages.

Supported targets: .NET Standard 2.0, .NET Framework 4.6.1 and 4.6.2, and .NET 10.

Release notes and breaking changes: https://github.com/sergey-brutsky/mi-home/wiki/Release-Notes-4.0
Migration guide: https://github.com/sergey-brutsky/mi-home/wiki/Migration-4.0
Gateway setup guide: https://github.com/sergey-brutsky/mi-home/wiki/Gateway-Setup
Worker Service guide: https://github.com/sergey-brutsky/mi-home/wiki/Worker-Service
