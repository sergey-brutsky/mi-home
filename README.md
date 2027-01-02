# C# Library for using xiaomi/aqara gateways in your automation scenarios

[![Build project](https://github.com/sergey-brutsky/mi-home/actions/workflows/build-and-test.yml/badge.svg)](https://github.com/sergey-brutsky/mi-home/actions/workflows/build-and-test.yml)
[![Tests](https://img.shields.io/endpoint?url=https://gist.githubusercontent.com/sergey-brutsky/d70d7e06eb53484b7514bfd63cec6885/raw/test_results.json)](https://github.com/sergey-brutsky/mi-home/actions/workflows/build-and-test.yml)
[![Code coverage](https://img.shields.io/endpoint?url=https://gist.githubusercontent.com/sergey-brutsky/d70d7e06eb53484b7514bfd63cec6885/raw/code_cov.json)](https://github.com/sergey-brutsky/mi-home/actions/workflows/build-and-test.yml)
[![CodeQL](https://github.com/sergey-brutsky/mi-home/actions/workflows/github-code-scanning/codeql/badge.svg)](https://github.com/sergey-brutsky/mi-home/actions/workflows/github-code-scanning/codeql)
[![Nuget](https://img.shields.io/nuget/v/mihomelib)](https://www.nuget.org/packages/MiHomeLib)
[![Nuget](https://img.shields.io/nuget/dt/mihomelib)](https://www.nuget.org/packages/MiHomeLib)
[![License](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/sergey-brutsky/mi-home/blob/master/LICENSE.md)

This library provides simple and flexible C# API for Xiaomi/Aqara gateways and smart devices.

Version 4.0 is a breaking release. Synchronous APIs and everything else marked obsolete in 3.5 are removed, constructors no longer access the network, value-change events report `ValueChange<T>`, and every asynchronous method accepts a `CancellationToken`. Review the migration guide before upgrading. [Migration to 4.0](https://github.com/sergey-brutsky/mi-home/wiki/Migration-4.0) · [Release summary](https://github.com/sergey-brutsky/mi-home/wiki/Release-Notes-4.0) · [Package usage](MiHomeLib/README.md)

![xiaomi-gateway-2](https://user-images.githubusercontent.com/5664637/118375593-46751980-b5cb-11eb-81f9-93b095401737.jpeg)

## Supported gateways

| Gateway | Market Model | Model |
|:--- |:---|:---|
[Xiaomi Gateway 2 China](https://github.com/sergey-brutsky/mi-home/wiki/Xiaomi-Gateway-2) | DGNWG02LM | lumi.gateway.v3 |
[Multimode Gateway](https://github.com/sergey-brutsky/mi-home/wiki/Multimode-Gateway) | ZNDMWG03LM | lumi.gateway.mgl03 |
[Multimode Gateway 2 Global](https://github.com/sergey-brutsky/mi-home/wiki/Multimode-Gateway-2-Global) | ZNDMWG04LM | lumi.gateway.mgl001 |
[Multimode Gateway 2 China](https://github.com/sergey-brutsky/mi-home/wiki/Multimode-Gateway-2-China) | DMWG03LM | lumi.gateway.mcn001 |
[Aqara Hub E1 China](https://github.com/sergey-brutsky/mi-home/wiki/Aqara-Hub-E1-China) | ZHWG16LM | lumi.gateway.aqcn02 |

## Supported wifi devices

| Device | Market Model | Model |
|:--- |:---|:---|
<br><img src="https://github.com/user-attachments/assets/ad53bb54-8fff-4ee4-b169-ccf2e4d76ec3" width="150"><br>[SmartMi Air Humidifier](https://github.com/sergey-brutsky/mi-home/wiki/Air-Humidifier-(CJJSQ01ZM)) | CJJSQ01ZM | zhimi.humidifier.v1 |
<br><img src="https://github.com/user-attachments/assets/03b9b58b-0fc8-4f12-a4bb-e3e2fff12adf" width="150"><br>[Xiaomi Mi Robot Vacuum Cleaner](https://github.com/sergey-brutsky/mi-home/wiki/Mi-Robot-Vacuum-(SDJQR02RR)) | SDJQR02RR | rockrobo.vacuum.v1 |
<br><img src="https://github.com/user-attachments/assets/8d619a4a-f3a9-46c8-afe9-825827cb6c4e" width="150"><br>[Mi Robot Mop 3C](https://github.com/sergey-brutsky/mi-home/wiki/Mi-Robot-Mop3C-(B106CN)) | B106CN | ijai.vacuum.v18 |
<br><img src="https://cdn.awsde0-fusion.fds.api.mi-img.com/iotweb-product-center/developer_1700550914105_9hTpU7mzlhiI0owZS4pNkPkvXZgZCpcb.png?GalaxyAccessKeyId=AKVGLQWBOVIRQ3XLEW&Expires=9223372036854775807&Signature=zc7C7QA6zoMDOgjZLTgtrIVzNQY=" width="150"><br>[Xiaomi Robot Vacuum X20 Plus](https://github.com/sergey-brutsky/mi-home/wiki/Xiaomi-Robot-Vacuum-X20-Plus) | X20 Plus | xiaomi.vacuum.c102gl |
<br><img src="https://github.com/user-attachments/assets/ec77bd4c-fd61-4522-8135-d0197cb32849" width="150"><br>[Xiaomi Smart Plug 2 Euro](https://github.com/sergey-brutsky/mi-home/wiki/Xiaomi-Smart-Plug-2-Euro-(ZNCZ302KK)) | ZNCZ302KK | cuco.plug.v2eur |
<br><img src="https://github.com/user-attachments/assets/70bfda35-7ab4-484e-9441-98b4bd5a7c40" width="150"><br>[Mijia Smart Socket 2 China](https://github.com/sergey-brutsky/mi-home/wiki/Mijia-Smart-Socket-2-China-(ZNCZ07CM)) | ZNCZ07CM | chuangmi.plug.212a01 |
<br><img src="https://github.com/user-attachments/assets/f3f3f029-80cb-4d13-8733-cea91d666412" width="150"><br>[Xiaomi Smart Air Purifier 4 Lite](https://home.miot-spec.com/spec/zhimi.airp.rma3) | AC-M17-SC | zhimi.airp.rma3 |

## Supported zigbee/ble devices

| Device support | Gateway 2 | Multimode Gateway | Multimode Gateway 2| Aqara Hub E1
|:---: |:---: |:---: |:---: |:---: |
| [Aqara Vibration Sensor](https://github.com/sergey-brutsky/mi-home/wiki/Aqara-Vibration-sensor-(DJT11LM))<br><img src="https://www.zigbee2mqtt.io/images/devices/DJT11LM.png" width="150"><br>DJT11LM | yes | yes | yes | yes
| [Xiaomi Door/Window Sensor](https://github.com/sergey-brutsky/mi-home/wiki/Xiaomi-Door-Window-sensor-(MCCGQ01LM))<br><img src="https://www.zigbee2mqtt.io/images/devices/MCCGQ01LM.png" width="150"><br>MCCGQ01LM | yes | yes | yes | yes
| [Xiaomi Door/Window Sensor 2](https://github.com/sergey-brutsky/mi-home/wiki/Xiaomi-Door-Window-sensor-2-(MCCGQ02HL))<br><img src="https://github.com/sergey-brutsky/mi-home/assets/5664637/4ac8671c-394d-4ef1-ba7a-be5f670ca103" width="150"><br>MCCGQ02HL | no | yes | yes | no
| [Aqara Door/Window Sensor](https://github.com/sergey-brutsky/mi-home/wiki/Aqara-Door-Window-sensor-(MCCGQ11LM))<br><img src="https://www.zigbee2mqtt.io/images/devices/MCCGQ11LM.png" width="150"><br>MCCGQ11LM | yes | yes | yes | yes
| [Xiaomi TH Sensor](https://github.com/sergey-brutsky/mi-home/wiki/Xiaomi-TH-sensor-(WSDCGQ01LM))<br><img src="https://www.zigbee2mqtt.io/images/devices/WSDCGQ01LM.png" width="150"><br>WSDCGQ01LM | yes | yes | yes | yes
| [Xiaomi TH Sensor 2](https://github.com/sergey-brutsky/mi-home/wiki/Xiaomi-TH-sensor-2-(LYWSD03MMC))<br><img src="https://www.zigbee2mqtt.io/images/devices/LYWSD03MMC.png" width="150"><br>LYWSD03MMC | no | yes | yes | no
| [Xiaomi TH Sensor 3](https://github.com/sergey-brutsky/mi-home/wiki/Xiaomi-TH-sensor-3-(MJWSD05MMC))<br><img src="https://cnbj1.fds.api.xiaomi.com/iotweb-product-center/10290.png" width="150"><br>MJWSD05MMC | no | yes | yes | no
| [Xiaomi Mesh Single Wall Switch](https://github.com/sergey-brutsky/mi-home/wiki/Xiaomi-Mesh-Single-Wall-Switch-(DHKG01CM))<br><img src="https://cnbj1.fds.api.xiaomi.com/iotweb-product-center/1945.png" width="150"><br>DHKG01CM | no | yes | yes | no
| [Xiaomi Mesh Double Wall Switch](https://github.com/sergey-brutsky/mi-home/wiki/Xiaomi-Mesh-Double-Wall-Switch-(DHKG02CM))<br><img src="https://cnbj1.fds.api.xiaomi.com/iotweb-product-center/1946.png" width="150"><br>DHKG02ZM (DHKG02CM) | no | yes | yes | no
| [Aqara TH Sensor](https://github.com/sergey-brutsky/mi-home/wiki/Aqara-TH-sensor-(WSDCGQ11LM))<br><img src="https://www.zigbee2mqtt.io/images/devices/WSDCGQ11LM.png" width="150"><br>WSDCGQ11LM | yes | yes | yes | yes
| [Aqara Water Leak Sensor](https://github.com/sergey-brutsky/mi-home/wiki/Aqara-Water-Leak-sensor-(SJCGQ11LM))<br><img src="https://www.zigbee2mqtt.io/images/devices/SJCGQ11LM.png" width="150"><br>SJCGQ11LM | yes | yes | yes | yes
| [Xiaomi Motion Sensor](https://github.com/sergey-brutsky/mi-home/wiki/Xiaomi-Motion-sensor-(RTCGQ01LM))<br><img src="https://www.zigbee2mqtt.io/images/devices/RTCGQ01LM.png" width="150"><br>RTCGQ01LM | yes | yes | yes | yes
| [Xiaomi Motion Sensor 2](https://github.com/sergey-brutsky/mi-home/wiki/Xiaomi-Motion-sensor-2-(RTCGQ02LM))<br><img src="https://www.zigbee2mqtt.io/images/devices/RTCGQ12LM.png" width="150"><br>RTCGQ02LM | no | yes | yes | no
| [Aqara Motion Sensor](https://github.com/sergey-brutsky/mi-home/wiki/Aqara-Motion-sensor-(RTCGQ11LM))<br><img src="https://www.zigbee2mqtt.io/images/devices/RTCGQ11LM.png" width="150"><br>RTCGQ11LM | yes | yes | yes | yes
| [Aqara Relay T1 EU (with N)](https://github.com/sergey-brutsky/mi-home/wiki/Aqara-Relay-T1-EU-(SSM%E2%80%90U01))<br><img src="https://www.zigbee2mqtt.io/images/devices/SSM-U01.png" width="150"><br>SSM-U01 | no | yes | yes | yes
| [Aqara Relay CN](https://github.com/sergey-brutsky/mi-home/wiki/Aqara-Relay-CN-(LLKZMK11LM))<br><img src="https://www.zigbee2mqtt.io/images/devices/LLKZMK11LM.png" width="150"><br>LLKZMK11LM | no | yes | yes | yes
| [Aqara Opple Switch (2 buttons)](https://github.com/sergey-brutsky/mi-home/wiki/Aqara-Opple-Switch-(2-buttons)-(WXCJKG11LM))<br><img src="https://www.zigbee2mqtt.io/images/devices/WXCJKG11LM.png" width="150"><br>WXCJKG11LM | no | yes | yes | yes
| [Aqara Opple Switch (4 buttons)](https://github.com/sergey-brutsky/mi-home/wiki/Aqara-Opple-Switch-(4-buttons)-(WXCJKG12LM))<br><img src="https://www.zigbee2mqtt.io/images/devices/WXCJKG12LM.png" width="150"><br>WXCJKG12LM | no | yes | yes | yes
| [Honeywell Smoke Sensor](https://github.com/sergey-brutsky/mi-home/wiki/Honeywell-Smoke-Sensor-(JTYJ%E2%80%90GD%E2%80%9001LM-BW))<br><img src="https://www.zigbee2mqtt.io/images/devices/JTYJ-GD-01LM-BW.png" width="150"><br>JTYJ-GD-01LM/BW | yes | yes | yes | yes
| [Honeywell Smoke Alarm](https://github.com/sergey-brutsky/mi-home/wiki/Honeywell-Smoke-Alarm-(JTYJ%E2%80%90GD%E2%80%9003MI))<br><img src="https://www.zigbee2mqtt.io/images/devices/JTYJ-GD-01LM-BW.png" width="150"><br>JTYJ-GD-03MI | no | yes | yes | no
| [Xiaomi Wireless Button](https://github.com/sergey-brutsky/mi-home/wiki/Xiaomi-Wireless-Button-(WXKG01LM))<br><img src="https://www.zigbee2mqtt.io/images/devices/WXKG01LM.png" width="150"><br>WXKG01LM | yes | yes | yes | yes
| [Xiaomi Wireless Button (BLE)](https://github.com/sergey-brutsky/mi-home/wiki/Xiaomi-Wireless-Button-(XMWXKG01LM))<br><img src="https://cnbj1.fds.api.xiaomi.com/iotweb-product-center/9095.png" alt="Xiaomi XMWXKG01LM" width="150"><br>XMWXKG01LM | no | yes | yes | no
| [Aqara Wireless Mini Switch](https://github.com/sergey-brutsky/mi-home/wiki/Aqara-Wireless-Mini-Switch-(WXKG11LM))<br><img src="https://www.zigbee2mqtt.io/images/devices/WXKG11LM.png" width="150"><br>WXKG11LM | yes | yes | yes | yes
| [Aqara Wireless Mini Switch E1](https://github.com/sergey-brutsky/mi-home/wiki/Aqara-Wireless-Mini-Switch-E1-(WXKG20LM))<br><img src="https://www.zigbee2mqtt.io/images/devices/WXKG20LM.png" width="150"><br>WXKG20LM | no | yes | yes | yes
| [Xiaomi Plug CN](https://github.com/sergey-brutsky/mi-home/wiki/Xiaomi-Plug-CN-(ZNCZ02LM))<br><img src="https://www.zigbee2mqtt.io/images/devices/ZNCZ02LM.png" width="150"><br>ZNCZ02LM | yes | yes | yes | yes
| [Aqara Double Wall Switch (no N)](https://github.com/sergey-brutsky/mi-home/wiki/Aqara-Double-Wall-Switch-(no-N)-(QBKG03LM))<br><img src="https://www.zigbee2mqtt.io/images/devices/QBKG03LM.png" width="150"><br>QBKG03LM | yes | yes | yes | yes
| [Aqara Double Wall Button CN](https://github.com/sergey-brutsky/mi-home/wiki/Aqara-Double-Wall-Button-CN-(WXKG02LM))<br><img src="https://www.zigbee2mqtt.io/images/devices/WXKG02LM_rev2.png" width="150"><br>WXKG02LM | yes | yes | yes | yes
| [PTX Wireless Switch (BLE)](https://github.com/sergey-brutsky/mi-home/wiki/PTX-YK1-QMIMB)<br><img src="https://github.com/user-attachments/assets/b72828f1-1202-4689-85a9-4391096062b4" width="150"><br>PTX-YK1-QMIMB | no | yes | yes | no
| [Aqara Cube EU](https://github.com/sergey-brutsky/mi-home/wiki/Aqara-Cube-EU-(MFKZQ01LM))<br><img src="https://www.zigbee2mqtt.io/images/devices/MFKZQ01LM.png" width="150"><br>MFKZQ01LM | yes | yes | yes | yes

## <a name="installation">Installation</a>

via nuget package manager

```nuget
Install-Package MiHomeLib
```

or

```nuget
dotnet add package MiHomeLib
```

or install via [GitHub packages](https://github.com/sergey-brutsky/mi-home/pkgs/nuget/MiHomeLib)

<a name="setup-xiaomi-gateway-2"></a>
<a name="setup-xiaomi-multimode-gateway-same-for-multimode-gateway-2"></a>
<a name="setup-aqara-hub-e1-gateway"></a>

## <a name="setup-gateway"></a>Gateway setup

Use MiHomeSetup to check readiness and prepare a supported gateway for the library. Run it from the repository root with the .NET 10 SDK and GNU Make installed.

- **Xiaomi Gateway 2:** requires LAN access/development mode and UDP multicast connectivity on the gateway's local network.
- **Multimode Gateway, Multimode Gateway 2 and Aqara Hub E1 China:** require MQTT on port 1883 and passwordless administrative Telnet on port 23. Automatic activation depends on the firmware; a miIO token and, on some firmware, a separate saved gateway key are required.

For `make gw check/setup` commands, supported firmware, credentials, reboot behavior and troubleshooting, follow the **[gateway setup guide in the wiki](https://github.com/sergey-brutsky/mi-home/wiki/Gateway-Setup)**. `check` is read-only; `setup` changes gateway access and may restart MQTT services.

For a long-running .NET Worker Service example with gateway registration, device events, and graceful shutdown, see the [Worker Service guide](https://github.com/sergey-brutsky/mi-home/wiki/Worker-Service).

## <a name="basic-scenario">Basic scenarios</a>

Subscribe during discovery and keep the gateway alive while listening. These console examples wait for Enter before disposing the gateway.
Constructors make no network requests: `DiscoverDevicesAsync` opens the connection when it is first needed, and MQTT gateways also expose `ConnectAsync` for an explicit connection check.
In async methods, `await using` waits for background work and active event handlers to finish; synchronous `using` remains available.

Xiaomi Gateway 2

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using MiHomeLib.XiaomiGateway2;

public static class Gateway2Example
{
    public static async Task RunAsync(string ip, string token, CancellationToken cancellationToken = default)
    {
        await using var gateway = new XiaomiGateway2(ip, token);
        gateway.OnDeviceDiscoveredAsync += device =>
        {
            Console.WriteLine(device);
            return Task.CompletedTask;
        };
        await gateway.DiscoverDevicesAsync(cancellationToken);
        var info = await gateway.GetInfoAsync(cancellationToken);
        Console.WriteLine($"{info.Model} {info.FirmwareVersion}");
        Console.ReadLine();
    }
}
```

Xiaomi Multimode Gateway

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using MiHomeLib;
using MiHomeLib.MqttGateway;

public static class MultimodeExample
{
    public static async Task RunAsync(string ip, string token, string did, CancellationToken cancellationToken = default)
    {
        await using var gateway = new MultimodeGateway(new MqttGatewayOptions { Ip = ip, Token = token, Did = did });
        gateway.OnDeviceDiscoveredAsync += device =>
        {
            Console.WriteLine(device);
            return Task.CompletedTask;
        };
        await gateway.ConnectAsync(cancellationToken);
        await gateway.DiscoverDevicesAsync(cancellationToken);
        Console.ReadLine();
    }
}
```

Xiaomi Multimode Gateway 2 Global

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using MiHomeLib;
using MiHomeLib.MqttGateway;

public static class Multimode2GlobalExample
{
    public static async Task RunAsync(string ip, string token, string did, CancellationToken cancellationToken = default)
    {
        await using var gateway = new MultimodeGateway2Global(new MqttGatewayOptions { Ip = ip, Token = token, Did = did });
        gateway.OnDeviceDiscoveredAsync += device =>
        {
            Console.WriteLine(device);
            return Task.CompletedTask;
        };
        await gateway.ConnectAsync(cancellationToken);
        await gateway.DiscoverDevicesAsync(cancellationToken);
        Console.ReadLine();
    }
}
```

Xiaomi Multimode Gateway 2 China

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using MiHomeLib;
using MiHomeLib.MqttGateway;

public static class Multimode2ChinaExample
{
    public static async Task RunAsync(string ip, string token, string did, CancellationToken cancellationToken = default)
    {
        await using var gateway = new MultimodeGateway2China(new MqttGatewayOptions { Ip = ip, Token = token, Did = did });
        gateway.OnDeviceDiscoveredAsync += device =>
        {
            Console.WriteLine(device);
            return Task.CompletedTask;
        };
        await gateway.ConnectAsync(cancellationToken);
        await gateway.DiscoverDevicesAsync(cancellationToken);
        Console.ReadLine();
    }
}
```

Aqara Hub E1 China

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using MiHomeLib;
using MiHomeLib.MqttGateway;

public static class HubE1Example
{
    public static async Task RunAsync(string ip, string token, string did, CancellationToken cancellationToken = default)
    {
        await using var gateway = new AqaraHubE1China(new MqttGatewayOptions { Ip = ip, Token = token, Did = did });
        gateway.OnDeviceDiscoveredAsync += device =>
        {
            Console.WriteLine(device);
            return Task.CompletedTask;
        };
        await gateway.ConnectAsync(cancellationToken);
        await gateway.DiscoverDevicesAsync(cancellationToken);
        Console.ReadLine();
    }
}
```

## Device information and lookup

`GetInfoAsync` requests `miIO.info` every time it is called; the constructor only creates the transport. `GetDevices` returns an `IReadOnlyList`, and `GetDeviceById<T>` returns `null` when the device has not been discovered:

```csharp
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiHomeLib;
using MiHomeLib.Devices;
using MiHomeLib.MiioDevices;
using MiHomeLib.XiaomiGateway2;

public static class DeviceLookupExample
{
    public static async Task RunAsync(string ip, string token, CancellationToken cancellationToken = default)
    {
        await using var gateway = new XiaomiGateway2(new Gateway2Options { Ip = ip, Token = token });
        await gateway.DiscoverDevicesAsync(cancellationToken);

        IReadOnlyList<GatewaySubDeviceBase> devices = gateway.GetDevices();
        Console.WriteLine($"Discovered {devices.Count} device(s).");

        const string plugId = "158d0000000000";
        var plug = gateway.GetDeviceById<XiaomiMiSmartPowerPlugCN>(plugId);
        if (plug is not null)
            await plug.PowerOnAsync(cancellationToken);

        var info = await gateway.GetInfoAsync(cancellationToken);
        Console.WriteLine($"{info.Model}, firmware {info.FirmwareVersion}, uptime {info.UptimeSeconds} s");
    }
}
```

## Several Gateway 2 devices in one network

All Gateway 2 devices send to the same multicast group. Create one `XiaomiGateway2` per gateway and set `GatewaySid`, so that each instance works only with its own gateway:

```csharp
await using var livingRoom = new XiaomiGateway2(new Gateway2Options { Ip = "192.168.1.10", Token = token, GatewaySid = "34ce00000001" });
await using var bedroom = new XiaomiGateway2(new Gateway2Options { Ip = "192.168.1.11", Token = token, GatewaySid = "34ce00000002" });
await livingRoom.DiscoverDevicesAsync();
await bedroom.DiscoverDevicesAsync();
```

To find the sid, run the discovery once with a single gateway on the network and read `gateway.Sid`.

On a computer with several network interfaces (Wi-Fi and Ethernet, Docker, VPN) the system may send multicast through the
wrong one, and the discovery ends with `TimeoutException`. Set `LocalAddress` to this computer's address in the gateway's network:

```csharp
await using var gateway = new XiaomiGateway2(new Gateway2Options { Ip = "192.168.1.10", Token = token, LocalAddress = "192.168.1.5" });
```

## Working with gateways of different kinds

`XiaomiGateway2` and all MQTT gateways implement `IMiHomeGateway`, so the discovery, the device list and the common events do
not depend on the kind of the gateway:

```csharp
IMiHomeGateway[] gateways =
[
    new XiaomiGateway2(new Gateway2Options { Ip = ip, Token = token }),
    new MultimodeGateway(new MqttGatewayOptions { Ip = ip, Token = token, Did = did }),
];
foreach (var item in gateways)
{
    item.OnDeviceDiscoveredAsync += device =>
    {
        Console.WriteLine($"Discovered: {device}");
        return Task.CompletedTask;
    };
    await item.DiscoverDevicesAsync();
}
```

## All device events in one place

Subscribe to `OnDeviceEventAsync` to receive events from every discovered sub-device connected to a gateway:

```csharp
gateway.OnDeviceEventAsync += deviceEvent =>
{
    Console.WriteLine($"{deviceEvent.Device.DeviceId}: {deviceEvent.EventName} " +
        $"({string.Join(", ", deviceEvent.Arguments)})");
    return Task.CompletedTask;
};
```

`Arguments` contains the values passed to the device-specific event handlers. For value changes, it contains a single
`ValueChange<T>` with the previous value, the new value and `TimestampUtc`. The device-specific and gateway event
handlers run concurrently.

## Device availability

Zigbee devices default to a three-hour silence timeout; BLE and Mesh devices have availability checking disabled by
default. Set `AvailabilityTimeout` to customize it or `null` to disable checking:

```csharp
gateway.OnDeviceDiscoveredAsync += device =>
{
    device.AvailabilityTimeout = TimeSpan.FromMinutes(90);
    device.OnAvailabilityChangedAsync += change =>
    {
        Console.WriteLine($"{device.DeviceId} available: {change.Current} (was {change.Previous})");
        return Task.CompletedTask;
    };
    return Task.CompletedTask;
};
```

`XiaomiGateway2.IsAvailable` stays `null` until a message from the gateway itself reaches the client, then changes to
`false` after the gateway is silent for `GatewayAvailabilityTimeout` (one minute by default). Its heartbeat is sent
over multicast, so it remains `null` if multicast does not reach the machine, for example over a VPN. The three-hour
Zigbee timeout is a conservative estimate and should be validated with the actual devices and gateway firmware.

While Gateway 2 is unavailable, the library joins the multicast group again on every availability check (once a minute),
so reports resume after a network outage without restarting the application. When the gateway answers again, the library
reads the state of doors, leak and smoke detectors, temperature sensors, plugs and wall switches. Only the values that
changed raise events. Clicks, motion and other momentary events sent during the outage are lost.

MQTT gateways reconnect by themselves and report the loss and the recovery of the connection:

```csharp
await using var gateway = new MultimodeGateway(new MqttGatewayOptions { Ip = ip, Token = token, Did = did });
gateway.OnConnectionLostAsync += () =>
{
    Console.WriteLine("Connection lost, reconnecting");
    return Task.CompletedTask;
};
gateway.OnConnectionRestoredAsync += () =>
{
    Console.WriteLine("Connection restored");
    return Task.CompletedTask;
};
await gateway.DiscoverDevicesAsync();
```

After the connection is restored, the library reads the state of Zigbee devices again, but only the values the gateway
can return: relay and plug states, load power, temperature, humidity, pressure, smoke density, battery and link quality.
A value that changed raises its usual change event, possibly after `OnConnectionRestoredAsync`. Contact, motion, button,
BLE and Mesh reports sent during the outage are lost, and the property gets its current value with the next report.

A device paired later is found by itself: a report from an unknown device repeats the discovery. Set
`DiscoverNewDevices = false` in `MqttGatewayOptions` to turn this off. A device unpaired from the gateway is removed by the
next `DiscoverDevicesAsync` call:

```csharp
await using var gateway = new MultimodeGateway(new MqttGatewayOptions { Ip = ip, Token = token, Did = did });
gateway.OnDeviceRemovedAsync += device =>
{
    Console.WriteLine($"Removed: {device.DeviceId}");
    return Task.CompletedTask;
};
await gateway.DiscoverDevicesAsync();
```

`XiaomiGateway2` has the same event. The removed object is disposed after the handlers return; if the device is paired
again, `OnDeviceDiscoveredAsync` passes a new one.

## Device capabilities

Capability interfaces let application code work with device features without checking concrete device types:

```csharp
using System.Collections.Generic;

IReadOnlyList<GatewaySubDeviceBase> devices = gateway.GetDevices();
foreach (var device in devices)
{
    if (device is ITemperatureSensor sensor)
        Console.WriteLine($"{sensor.Temperature}°C");
    if (device is ISwitchable switchable)
        await switchable.TurnOnAsync();
}
```

| Interface | Device feature |
|:---|:---|
| `ITemperatureSensor` | Temperature |
| `IHumiditySensor` | Relative humidity |
| `IPressureSensor` | Pressure |
| `IBatteryPowered` | Battery percentage |
| `ILinkQualityReporter` | Link quality |
| `IPowerMeter` | Current load power |
| `IContactSensor` | Open/closed contact state |
| `ISmokeSensor` | Smoke alarm state |
| `ISwitchable` | On/off state and control |

Contact, smoke and switch states are `null` until the device reports them. `HasKnownState` tells the same for the
properties of a device that cannot be `null`, for example `WindowDoorSensorBase.Contact` or `AqaraWaterLeakSensor.Moisture`. Capability membership
depends on the device model. Dual-channel switching controls and motion-sensor behavior are not generalized in this
release, though the dual relay exposes its listed power-meter and link-quality properties.

## Custom MIoT devices

`MiotGenericDevice` is the only class you can inherit from. Implement a custom MIoT device by deriving from it,
passing `MiioDeviceOptions` to the base constructor and calling the protected `GetPropertyAsync`/`SetPropertyAsync`/
`CallActionAsync` helpers with the service and property/action identifiers from the device specification:

```csharp
using System.Threading;
using System.Threading.Tasks;
using MiHomeLib;
using MiHomeLib.MiioDevices;

public sealed class MyPlug(MiioDeviceOptions options) : MiotGenericDevice(options)
{
    public Task<bool> GetPowerAsync(CancellationToken cancellationToken = default) =>
        GetPropertyAsync(2, 1, bool.Parse, cancellationToken);
    public Task SetPowerAsync(bool on, CancellationToken cancellationToken = default) =>
        SetPropertyAsync(2, 1, on, cancellationToken);
}
```

The constructor makes no network requests. Create the device with `new MyPlug(new MiioDeviceOptions { Ip = ip, Token = token })`,
call `GetInfoAsync` if you need the device description, and use `using` to dispose it. `SetPropertyAsync` and
`CallActionAsync` accept primitives, strings, enums, `JsonNode`, and arrays or dictionaries of those; other objects
throw `NotSupportedException`. Use the [MIoT specification](https://miot-spec.org/) or the `tools/MiotSpecImporter`
described below to find the identifiers.

## <a name="logging">Logging</a>

The library is silent by default. To see what happens inside, set `LoggerFactory` in the gateway options. The gateway and all its devices log through it:

```csharp
using System.Threading;
using System.Threading.Tasks;
using MiHomeLib;
using MiHomeLib.MqttGateway;
using Microsoft.Extensions.Logging;

public static class LoggingExample
{
    public static async Task CreateAsync(string ip, string token, string did, CancellationToken cancellationToken = default)
    {
        using var loggerFactory = LoggerFactory.Create(builder =>
            builder.AddConsole().SetMinimumLevel(LogLevel.Debug));
        await using var gateway = new MultimodeGateway(new MqttGatewayOptions
        {
            Ip = ip, Token = token, Did = did, LoggerFactory = loggerFactory
        });
        await gateway.DiscoverDevicesAsync(cancellationToken);
    }
}
```

Install `Microsoft.Extensions.Logging.Console` to use `AddConsole`. Set a process-wide default for subsequently created devices with `MiHomeLib.MiHomeLogging.SetLoggerFactory(loggerFactory)`.

Levels: `Debug` shows every message received from the gateway, `Information` discovery and connection events, `Warning` messages or devices the library does not support yet. Each device logs under its own type name, e.g. `MiHomeLib.Devices.XiaomiSmartWirelessSwitch`, so logging can be enabled for one device only.



## <a name="metrics">Metrics</a>

MiHomeLib publishes metrics through `System.Diagnostics.Metrics`. Subscribe with a `MeterListener`; no OpenTelemetry
dependency is required:

```csharp
using System.Diagnostics.Metrics;

var listener = new MeterListener
{
    InstrumentPublished = (instrument, meterListener) =>
    {
        if (instrument.Meter.Name == MiHomeDiagnostics.MeterName)
            meterListener.EnableMeasurementEvents(instrument);
    }
};
listener.SetMeasurementEventCallback<double>((instrument, measurement, tags, _) =>
    Console.WriteLine($"{instrument.Name}: {measurement}"));
listener.SetMeasurementEventCallback<long>((instrument, measurement, tags, _) =>
    Console.WriteLine($"{instrument.Name}: {measurement}"));
listener.Start();
```

| Instrument | Unit | Tags |
|:---|:---|:---|
| `mihome.miio.request.duration` | `ms` | `method`, `outcome` (`success`, `timeout`, `error`) |
| `mihome.miio.request.retries` | `{retry}` | `method` |
| `mihome.mqtt.connection.lost` | `{event}` | — |
| `mihome.mqtt.connection.restored` | `{event}` | — |
| `mihome.messages.received` | `{message}` | `gateway` (`XiaomiGateway2`, `Mqtt`) |
| `mihome.messages.dropped` | `{message}` | `gateway`, `reason` (`buffer_full`, `foreign_gateway`, `invalid_discovery_row`, `malformed`, `receive_error`, `unconfirmed_device_buffer`, `unknown_device`, `unsupported_model`, `unsupported_topic`) |
| `mihome.devices.availability.changed` | `{change}` | `available` |

## <a name="documentation">Documentation</a>

Check detailed documentation on how to work with different devices in the [project's WIKI](https://github.com/sergey-brutsky/mi-home/wiki)

## <a name="contribution">Contribution</a>

Your pull requests are welcome to replenish the database of supported devices

To add a MIoT device, download its instance JSON from `https://miot-spec.org/miot-spec-v2/instance?type=<urn>`,
then run `dotnet run --project tools/MiotSpecImporter -- <path-to-instance.json>`. The importer works offline and prints
`MiotProperty` attributes. Add them to a new `partial` class derived from `MiotGenericDevice`; implement enum properties
and MIoT actions manually, then add tests for the device.

The `MiotProperty` generator is meant for new devices only. Existing MIoT devices keep their hand-written
`Get`/`Set` methods and are not converted to it.

When adding a device, update the supported-device table in this README;
`ReadmeSupportedDevicesTests` verifies it matches the registrations.
