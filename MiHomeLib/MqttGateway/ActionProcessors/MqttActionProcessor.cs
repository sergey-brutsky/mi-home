using System;
using System.Collections.Generic;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using MiHomeLib.Devices;
using MiHomeLib.Helpers;

namespace MiHomeLib.MqttGateway.ActionProcessors;

internal sealed class MqttActionProcessor : IActionProcessor
{
    internal const string Report = "report";
    internal const string Heartbeat = "heartbeat";
    internal const string EventOccurred = "event_occured";
    internal const string BleEvent = "_async.ble_event";

    private sealed record Definition(
        Func<JsonElement, (string Did, JsonElement Payload, DateTime? Time)> Read,
        Func<JsonElement, JsonElement> DeviceIdSource,
        string LoggerName);

    private static readonly Dictionary<string, Definition> Definitions = new()
    {
        [Report] = new(ReadReport, MqttJson.Object, "ZigbeeReportCommandProcessor"),
        [Heartbeat] = new(ReadHeartbeat, MqttJson.HeartbeatItem, "ZigbeeHeartBeatCommandProcessor"),
        [EventOccurred] = new(ReadEventOccurred, MqttJson.Parameters, "EventOccuredMethodProcessor"),
        [BleEvent] = new(ReadBleEvent, message => MqttJson.BleDevice(MqttJson.Parameters(message)), "AsyncBleEventMethodProcessor"),
    };

    private readonly string _action;
    private readonly Func<JsonElement, (string Did, JsonElement Payload, DateTime? Time)> _read;
    private readonly Func<JsonElement, JsonElement> _deviceIdSource;
    private readonly ILogger _logger;
    private readonly MqttDeviceDispatcher _dispatcher;

    private MqttActionProcessor(string action,
        Func<JsonElement, (string Did, JsonElement Payload, DateTime? Time)> read,
        Func<JsonElement, JsonElement> deviceIdSource, GatewayDevices devices, ILoggerFactory loggerFactory,
        Action<string>? onUnknownDevice)
    {
        _action = action;
        _read = read;
        _deviceIdSource = deviceIdSource;
        _logger = loggerFactory.CreateLogger("MiHomeLib.MqttGateway.ActionProcessors." + Definitions[action].LoggerName);
        _dispatcher = new MqttDeviceDispatcher(devices, _logger, action, onUnknownDevice);
    }

    internal static MqttActionProcessor Create(string action, GatewayDevices devices, ILoggerFactory loggerFactory,
        Action<string>? onUnknownDevice = null)
    {
        var definition = Definitions[action];
        return new MqttActionProcessor(action, definition.Read, definition.DeviceIdSource, devices, loggerFactory, onUnknownDevice);
    }

    public string ReadDeviceId(JsonElement message) => MqttJson.DeviceId(_deviceIdSource(message));

    public void ProcessMessage(JsonElement json)
    {
        if (MqttJson.TryRead(() => _read(json), _logger, _action, out var message))
            _dispatcher.Dispatch(message.Did, message.Payload, message.Time);
    }

    private static (string Did, JsonElement Payload, DateTime? Time) ReadReport(JsonElement json)
    {
        var message = MqttJson.Object(json);
        var did = MqttJson.DeviceId(message);
        var time = MqttJson.Number(message.GetProperty("time")).UnixMilliSecondsToDateTime();
        var miSpec = MqttJson.Optional(message, "mi_spec");
        var values = MqttJson.Array(MqttJson.HasValue(miSpec) ? miSpec : message.GetProperty("params"));
        return (did, values, time);
    }

    private static (string Did, JsonElement Payload, DateTime? Time) ReadHeartbeat(JsonElement json)
    {
        var item = MqttJson.HeartbeatItem(json);
        var did = MqttJson.DeviceId(item);
        var time = MqttJson.Number(item.GetProperty("time")).UnixMilliSecondsToDateTime();
        return (did, MqttJson.Array(item.GetProperty("res_list")), time);
    }

    private static (string Did, JsonElement Payload, DateTime? Time) ReadEventOccurred(JsonElement json)
    {
        var parameters = MqttJson.Parameters(json);
        var did = MqttJson.DeviceId(parameters);
        MqttJson.Number(parameters.GetProperty("siid"));
        MqttJson.Number(parameters.GetProperty("eiid"));
        return (did, parameters, null);
    }

    private static (string Did, JsonElement Payload, DateTime? Time) ReadBleEvent(JsonElement json)
    {
        var parameters = MqttJson.Parameters(json);
        var did = MqttJson.DeviceId(MqttJson.BleDevice(parameters));
        var time = MqttJson.Number(parameters.GetProperty("gwts")).UnixSecondsToDateTime();
        // ProtocolMessageReader validates individual events without discarding the rest of the batch.
        return (did, parameters, time);
    }
}
