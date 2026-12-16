using System;
using System.Globalization;
using System.Text.Json;
using MiHomeLib.MqttGateway.ActionProcessors;
using MiHomeLib.Protocols;

namespace MiHomeLib.MqttGateway.Discovery;

// Only known, single measurements are replaceable. All other payloads retain event ordering.
internal static class DiscoveryReading
{
    internal static (string? Key, bool Invalid) Classify(JsonElement message)
    {
        var parameters = Field(message, "params");
        var command = Field(message, "cmd");
        if (command.ValueKind == JsonValueKind.String)
        {
            var resource = command.GetString() switch
            {
                ZigbeeReportCommandProcessor.ACTION when Field(message, "mi_spec").ValueKind is
                    JsonValueKind.Null or JsonValueKind.Undefined => Single(parameters),
                ZigbeeHeartBeatCommandProcessor.ACTION => Single(Field(Single(parameters), "res_list")),
                _ => default
            };
            var name = Field(resource, "res_name");
            if (name.ValueKind != JsonValueKind.String) return default;
            var key = name.GetString();
            return key switch
            {
                "8.0.2001" or "8.0.2007" or "8.0.2006" => (key, Number(resource, "value") is not (>= 0 and <= 255)),
                "8.0.2008" or "0.1.85" or "0.2.85" or "0.3.85" => (key, Number(resource, "value") is null),
                _ => default
            };
        }

        var method = Field(message, "method");
        if (method.ValueKind == JsonValueKind.String)
        {
            if (method.GetString() != AsyncBleEventMethodProcessor.ACTION) return default;
            var item = Single(Field(parameters, "evt"));
            var data = Field(item, "edata");
            return Number(item, "eid") switch
            {
                4100 => ("ble.temperature", !IsValidHex(data, 2)),
                4102 => ("ble.humidity", !IsValidHex(data, 2)),
                4106 => ("ble.battery", !IsValidHex(data, 1)),
                _ => default
            };
        }

        // properties_changed batches have already been split into individual properties.
        var value = Field(message, "value");
        return (Number(message, "siid"), Number(message, "piid")) switch
        {
            (2, 1003) => ("miot.battery", !byte.TryParse(value.ToString(), out var battery) || battery > 100),
            (3, 1001) => ("miot.temperature", !float.TryParse(value.ToString(), NumberStyles.Any,
                CultureInfo.InvariantCulture, out var temperature) || float.IsNaN(temperature) || float.IsInfinity(temperature)),
            (3, 1002) => ("miot.humidity", !byte.TryParse(value.ToString(), out _)),
            _ => default
        };
    }

    private static bool IsValidHex(JsonElement value, int bytes)
    {
        if (value.ValueKind != JsonValueKind.String) return false;
        try
        {
            BleValueDecoder.DecodeUnsignedLittleEndian(value.GetString()!, bytes);
            return true;
        }
        catch (FormatException) { return false; }
    }

    private static JsonElement Single(JsonElement array) =>
        array.ValueKind == JsonValueKind.Array && array.GetArrayLength() == 1 ? array[0] : default;

    private static JsonElement Field(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) ? value : default;

    private static int? Number(JsonElement item, string name)
    {
        var field = Field(item, name);
        return field.ValueKind == JsonValueKind.Number && field.TryGetInt32(out var value) ? value : null;
    }
}
