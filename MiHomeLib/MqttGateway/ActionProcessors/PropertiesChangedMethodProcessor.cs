using MiHomeLib.Devices;
using System;
using System.Collections.Generic;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace MiHomeLib.MqttGateway.ActionProcessors;

internal sealed class PropertiesChangedMethodProcessor : IActionProcessor
{
    public const string ACTION = "properties_changed";
    private readonly ILogger _logger;
    private readonly MqttDeviceDispatcher _dispatcher;

    public PropertiesChangedMethodProcessor(GatewayDevices devices, ILoggerFactory loggerFactory, Action<string>? onUnknownDevice = null)
    {
        _logger = loggerFactory.CreateLogger<PropertiesChangedMethodProcessor>();
        _dispatcher = new MqttDeviceDispatcher(devices, _logger, ACTION, onUnknownDevice);
    }

    // A properties_changed batch is buffered one property at a time.
    public string ReadDeviceId(JsonElement message) => MqttJson.DeviceId(message);

    public void ProcessMessage(JsonElement json) => ProcessMessage(json, DispatchProperty);

    internal void DispatchProperty(string did, JsonElement property) => _dispatcher.Dispatch(did, property, null);

    internal void ProcessMessage(JsonElement json, Action<string, JsonElement> dispatch)
    {
        if (!MqttJson.TryRead(() => MqttJson.Array(MqttJson.Object(json).GetProperty("params")),
                _logger, ACTION, out var items)) return;
        foreach (var item in items.EnumerateArray())
        {
            // One malformed property must not discard the rest of the batch.
            if (MqttJson.TryRead(() => ReadProperty(item), _logger, ACTION, out var did))
                dispatch(did, item);
        }
    }

    private string ReadProperty(JsonElement item)
    {
        var property = MqttJson.Object(item);
        var did = ReadDeviceId(property);
        MqttJson.Number(property.GetProperty("siid"));
        MqttJson.Number(property.GetProperty("piid"));
        if (!MqttJson.HasValue(MqttJson.Optional(property, "value")))
            throw new FormatException("Property has no value.");
        return did;
    }
}
