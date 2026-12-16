## 4.1.1

- Start the MQTT acknowledgement timeout after sending the command so a slow send leaves time for the device to respond.
- Ignore malformed miIO hello replies while waiting for a valid reply.
- Close MQTT connections when disposal overlaps the initial handshake.
- Skip acknowledgement parsing when no MQTT commands are pending.
- Let discovery cancellation stop waiting for subscribers and make asynchronous disposal wait for handlers that are still running.
- Start Gateway 2 discovery handlers before processing the next report so clients can subscribe to button events immediately.
- Buffer early Zigbee reports and heartbeats alongside BLE and Mesh updates until MQTT discovery subscribers finish.
- When an unconfirmed device's queue fills, prioritize events and newer measurements over older readings.
- Wait for a live MQTT connection when `ConnectAsync` is called during automatic reconnect.
- Resume pending discovery notifications after cancellation and limit buffering for unconfirmed devices.
- Continue Zigbee discovery when an initial property value is invalid.
- Process valid MQTT acknowledgements even if another entry in the same response is malformed.
- Use the same device ID for buffering and dispatch, track unconfirmed queues separately, and prevent invalid readings from evicting valid samples.
- Verify the identifiers supplied in MIoT write and action responses.

Supported targets: .NET Standard 2.0, .NET Framework 4.6.1 and 4.6.2, and .NET 10.

Release notes and breaking changes: https://github.com/sergey-brutsky/mi-home/wiki/Release-Notes-4.0
Migration guide: https://github.com/sergey-brutsky/mi-home/wiki/Migration-4.0
Gateway setup guide: https://github.com/sergey-brutsky/mi-home/wiki/Gateway-Setup
Worker Service guide: https://github.com/sergey-brutsky/mi-home/wiki/Worker-Service
