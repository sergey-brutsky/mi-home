## 4.1.7

- Gateway 2 receives reports again after a network outage: while the gateway is unavailable, the library joins the multicast group again once a minute and asks the gateway for its state.
- Gateway 2: negative temperatures of Xiaomi and Aqara temperature sensors are read correctly when the system language is Arabic, Hebrew, Persian or similar; previously such a value was skipped with a warning.

Supported targets: .NET Standard 2.0, .NET Framework 4.6.1 and 4.6.2, and .NET 10.

Release notes and breaking changes: https://github.com/sergey-brutsky/mi-home/wiki/Release-Notes-4.0
Migration guide: https://github.com/sergey-brutsky/mi-home/wiki/Migration-4.0
Gateway setup guide: https://github.com/sergey-brutsky/mi-home/wiki/Gateway-Setup
Worker Service guide: https://github.com/sergey-brutsky/mi-home/wiki/Worker-Service
