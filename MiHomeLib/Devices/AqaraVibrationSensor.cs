using MiHomeLib.Protocols;
using System;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiHomeLib.MqttGateway;

namespace MiHomeLib.Devices;

/// <summary>DJT11LM vibration sensor shared by Xiaomi Gateway 2 and Lumi MQTT gateways.</summary>
[ProtocolDeviceModel(DeviceProtocol.XiaomiGateway2, XIAOMI_GATEWAY2_MODEL)]
[ProtocolDeviceModel(DeviceProtocol.LumiMqtt, LUMI_MQTT_MODEL)]
public sealed class AqaraVibrationSensor : LumiBatteryDeviceBase, IProtocolMappedManageableDevice
{
    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "DJT11LM";
    /// <summary>Model ID reported by Xiaomi Gateway 2.</summary>
    public const string XIAOMI_GATEWAY2_MODEL = "vibration";
    /// <summary>Model ID reported by Lumi MQTT gateways.</summary>
    public const string LUMI_MQTT_MODEL = "lumi.vibration.aq1";

    /// <summary>Sensitivity levels accepted by the vibration sensor.</summary>
    public enum SensitivityState
    {
        /// <summary>Low sensitivity.</summary>
        Low = 21,
        /// <summary>Medium sensitivity.</summary>
        Middle = 11,
        /// <summary>High sensitivity.</summary>
        High = 1,
    }

    private const string SENSIVITY_RES_NAME = "14.1.85";

    /// <inheritdoc/>
    public override string DeviceId { get; }
    /// <summary>Short identifier supplied when the device is discovered.</summary>
    public int ShortId { get; }

    /// <summary>
    /// Tilt angle 0-180 after the last tilt, 0 until the first report
    /// </summary>
    public int FinalTiltAngle { get; private set; }

    /// <summary>
    /// Sensor orientation reported by Xiaomi Gateway 2, (0, 0, 0) until the first report and on Lumi MQTT gateways
    /// </summary>
    public (int X, int Y, int Z) Coordinates { get; private set; }

    /// <summary>
    /// Bed activity 0-255. The vendor does not document it, see
    /// https://github.com/Danielhiversen/PyXiaomiGateway/issues/86#issuecomment-418135852
    /// </summary>
    public int BedActivity { get; private set; }





    /// <summary>Raised for each vibration report.</summary>
    public event Func<Task> OnVibrationAsync = () => Task.CompletedTask;
    /// <summary>Raised for each tilt report.</summary>
    public event Func<Task> OnTiltAsync = () => Task.CompletedTask;
    /// <summary>Raised for each free-fall report.</summary>
    public event Func<Task> OnFreeFallAsync = () => Task.CompletedTask;

    /// <summary>
    /// Raised on every report of the tilt angle, even if the value has not changed
    /// </summary>
    public event Func<ValueChange<int>, Task> OnFinalTiltAngleAsync = _ => Task.CompletedTask;

    /// <summary>
    /// Raised on every report of the coordinates (Xiaomi Gateway 2 only), even if they have not changed
    /// </summary>
    public event Func<ValueChange<(int X, int Y, int Z)>, Task> OnCoordinatesChangeAsync = _ => Task.CompletedTask;

    /// <summary>
    /// Raised on every report of the bed activity, even if the value has not changed
    /// </summary>
    public event Func<ValueChange<int>, Task> OnBedActivityAsync = _ => Task.CompletedTask;





    /// <summary>Creates the device with its identifiers and logger factory.</summary>
    public AqaraVibrationSensor(string deviceId, int shortId, ILoggerFactory loggerFactory) : base(loggerFactory)
    {
        DeviceId = deviceId;
        ShortId = shortId;
    }

    void IProtocolMappedManageableDevice.SetMqttTransport(IMqttTransport mqttTransport) => AttachMqttTransport(mqttTransport);

    private protected override void ConfigureProtocolMap(ProtocolDeviceMap map)
    {
        map.XiaomiGateway2("status", value =>
        {
            switch (value.ReadString())
            {
                case "vibrate": RaiseEvent(nameof(OnVibrationAsync), OnVibrationAsync); break;
                case "tilt": RaiseEvent(nameof(OnTiltAsync), OnTiltAsync); break;
                case "free_fall": RaiseEvent(nameof(OnFreeFallAsync), OnFreeFallAsync); break;
            }
        });
        map.XiaomiGateway2("final_tilt_angle", value => { if (TryGetGateway2Int(value, out var angle)) UpdateFinalTiltAngle(angle); });
        map.XiaomiGateway2("coordination", UpdateGateway2Coordinates);
        map.XiaomiGateway2("bed_activity", value => { if (TryGetGateway2Int(value, out var activity)) UpdateBedActivity(activity); });

        map.LumiMqtt("13.1.85", value =>
        {
            switch (value.ReadInt32())
            {
                case 1: RaiseEvent(nameof(OnVibrationAsync), OnVibrationAsync); break;
                case 2: RaiseEvent(nameof(OnTiltAsync), OnTiltAsync); break;
                case 3: RaiseEvent(nameof(OnFreeFallAsync), OnFreeFallAsync); break;
            }
        });
        map.LumiMqtt("0.2.85", value => UpdateFinalTiltAngle(value.ReadInt32()));
        map.LumiMqtt("0.1.85", value => UpdateBedActivity(value.ReadInt32()));
        MapBattery(map);
    }
    /// <summary>Sets the detector sensitivity mode.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public async Task SetSensitivityAsync(SensitivityState state, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var transport = RequireZigBee($"Device '{DeviceId}' accepts commands only on Lumi MQTT gateways (Multimode Gateway, Aqara Hub E1).");
        await transport.SendWriteCommandAsync(DeviceId, SENSIVITY_RES_NAME, (int)state, cancellationToken).ConfigureAwait(false);
    }


    // "x,y,z"
    private void UpdateGateway2Coordinates(JsonElement value)
    {
        var parts = value.ValueKind == JsonValueKind.String ? value.ReadString().Split(',') : [];
        if (parts.Length != 3 ||
            !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var x) ||
            !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var y) ||
            !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var z))
        {
            _logger.LogWarning("Coordinates '{Value}' are not 'x,y,z'", value.GetRawText());
            return;
        }

        SetAndRaise(nameof(OnCoordinatesChangeAsync), Coordinates, () => Coordinates = (x, y, z), OnCoordinatesChangeAsync);
    }

    private void UpdateFinalTiltAngle(int value) => SetAndRaise(nameof(OnFinalTiltAngleAsync), FinalTiltAngle, () => FinalTiltAngle = value, OnFinalTiltAngleAsync);

    private void UpdateBedActivity(int value) => SetAndRaise(nameof(OnBedActivityAsync), BedActivity, () => BedActivity = value, OnBedActivityAsync);





    /// <inheritdoc/>
    public override string ToString()
    {
        if (IsInitializedFor(DeviceProtocol.XiaomiGateway2))
            return $"Device: {MARKET_MODEL} {Model ?? XIAOMI_GATEWAY2_MODEL} {DeviceId}, Voltage: {Voltage}V, FinalTiltAngle: {FinalTiltAngle}";

        if (IsInitializedFor(DeviceProtocol.LumiMqtt))
            return $"Device: {MARKET_MODEL} {Model ?? LUMI_MQTT_MODEL} {DeviceId}, Voltage: {Voltage}V, BatteryPercent: {BatteryPercent}%, " +
                   $"FinalTiltAngle: {FinalTiltAngle}, ChipTemperature: {ChipTemperature}°C, LinkQuality: {LinkQuality}";

        return $"Device: {MARKET_MODEL} {DeviceId}";
    }
}
