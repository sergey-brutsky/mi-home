using MiHomeLib.Protocols;
using System;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiHomeLib.MqttGateway;

namespace MiHomeLib.Devices;

/// <summary>JTYJ-GD-01LM/BW smoke detector shared by Xiaomi Gateway 2 and Lumi MQTT gateways.</summary>
[ProtocolDeviceModel(DeviceProtocol.XiaomiGateway2, XIAOMI_GATEWAY2_MODEL)]
[ProtocolDeviceModel(DeviceProtocol.LumiMqtt, LUMI_MQTT_MODEL)]
public sealed class XiaomiHoneywellSmokeDetector : ProtocolMappedDeviceBase, IProtocolMappedManageableDevice, ILinkQualityReporter, ISmokeSensor
{
    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "JTYJ-GD-01LM/BW";
    /// <summary>Model ID reported by Xiaomi Gateway 2.</summary>
    public const string XIAOMI_GATEWAY2_MODEL = "smoke";
    /// <summary>Model ID reported by Lumi MQTT gateways.</summary>
    public const string LUMI_MQTT_MODEL = "lumi.sensor_smoke";
    /// <summary>Command value that starts the detector self-test.</summary>
    public const int SELF_TEST_MAGIC_NUMBER = 50397184; // only God knows why this number

    /// <summary>Sensitivity settings accepted by the smoke detector.</summary>
    public enum SensitivityMode
    {
        // I don't know why exactly these numbers have been selected by vendor
        /// <summary>The no-smoke sensitivity setting.</summary>
        NoSmoke = 67174400,
        /// <summary>The low-smoke sensitivity setting.</summary>
        LowSmoke = 67239936,
        /// <summary>The medium-smoke sensitivity setting.</summary>
        MiddleSmoke = 67305472,
    }

    private const string SMOKE_MODE_RES_NAME = "14.1.85";

    /// <inheritdoc/>
    public override string DeviceId { get; }
    /// <summary>Short identifier supplied when the device is discovered.</summary>
    public int ShortId { get; }

    /// <summary>
    /// True while the detector reports smoke
    /// </summary>
    public bool Alarm { get; private set; }
    bool? ISmokeSensor.IsSmokeDetected => HasKnownState ? Alarm : null;

    /// <summary>True after the first alarm report; until then <see cref="Alarm"/> is false by default.</summary>
    public bool HasKnownState { get; private set; }

    /// <summary>
    /// Smoke density as the detector reports it, 0 until the first report
    /// </summary>
    public int SmokeDensity { get; private set; }

    /// <summary>
    /// Reported by Xiaomi Gateway 2 always, by Lumi MQTT gateways only if the detector sends it
    /// </summary>
    public float Voltage { get; private set; }

    /// <summary>
    /// Reported by Lumi MQTT gateways only, always 0 on Xiaomi Gateway 2
    /// </summary>
    public byte LinkQuality { get; private set; }

    /// <summary>
    /// Reported by Lumi MQTT gateways only, always 0 on Xiaomi Gateway 2
    /// </summary>
    public byte ChipTemperature { get; private set; }

    /// <summary>
    /// Raised when the detector reports smoke
    /// </summary>
    public event Func<Task> OnAlarmAsync = () => Task.CompletedTask;

    /// <summary>
    /// Raised when the detector reports there is no smoke (anymore)
    /// </summary>
    public event Func<Task> OnAlarmStoppedAsync = () => Task.CompletedTask;

    /// <summary>
    /// Raised on every report of the smoke density, even if the value has not changed; the previous and the new values are passed in
    /// <see cref="ValueChange{T}"/>
    /// </summary>
    public event Func<ValueChange<int>, Task> OnSmokeDensityChangeAsync = _ => Task.CompletedTask;

    /// <summary>Raised when Lumi MQTT gateways report the sensitivity mode; the new mode is passed as an argument.</summary>
    public event Func<SensitivityMode, Task> OnSmokeSensitivityModeChangedAsync = _ => Task.CompletedTask;

    /// <summary>
    /// Raised on every report of the voltage, even if the value has not changed; the previous and the new values are passed in
    /// <see cref="ValueChange{T}"/>
    /// </summary>
    public event Func<ValueChange<float>, Task> OnVoltageChangeAsync = _ => Task.CompletedTask;

    /// <summary>
    /// Raised on every report of the link quality, even if the value has not changed; the previous and the new values are passed in
    /// <see cref="ValueChange{T}"/>
    /// </summary>
    public event Func<ValueChange<byte>, Task> OnLinkQualityChangeAsync = _ => Task.CompletedTask;

    /// <summary>
    /// Raised on every report of the chip temperature, even if the value has not changed; the previous and the new values are passed in
    /// <see cref="ValueChange{T}"/>
    /// </summary>
    public event Func<ValueChange<byte>, Task> OnChipTemperatureChangeAsync = _ => Task.CompletedTask;

    /// <summary>Creates the device with its identifiers and logger factory.</summary>
    public XiaomiHoneywellSmokeDetector(string deviceId, int shortId, ILoggerFactory loggerFactory) : base(loggerFactory)
    {
        DeviceId = deviceId;
        ShortId = shortId;
    }

    void IProtocolMappedManageableDevice.SetMqttTransport(IMqttTransport mqttTransport) => AttachMqttTransport(mqttTransport);

    internal override bool HasReadableGateway2State => true;

    private protected override void ConfigureProtocolMap(ProtocolDeviceMap map)
    {
        map.XiaomiGateway2("alarm", value => { if (TryGetGateway2Int(value, out var alarm)) UpdateAlarm(alarm == 1); });
        map.XiaomiGateway2("density", value => { if (TryGetGateway2Int(value, out var density)) UpdateSmokeDensity(density); });
        map.XiaomiGateway2("voltage", value => UpdateVoltage(value.ReadInt32() / 1000f));

        map.LumiMqtt("13.1.85", value => UpdateAlarm(value.ReadInt32() == 1));
        map.LumiMqtt("0.1.85", "density",
            value => UpdateSmokeDensity(value.ReadInt32()),
            value => SmokeDensity = value.GetValue<int>(),
            value => UpdateIfChanged(SmokeDensity, value.GetValue<int>(), UpdateSmokeDensity));
        map.LumiMqtt(SMOKE_MODE_RES_NAME, value => ReportSensitivity(value.ReadInt32()));
        // Not read at discovery: the detector was never asked for it, it is taken when it comes with a report
        map.LumiMqtt("8.0.2008", value => UpdateVoltage(value.ReadInt32() / 1000f));
        map.LumiMqtt("8.0.2007", "lqi",
            value => UpdateLinkQuality(value.ReadByte()),
            value => LinkQuality = checked((byte)value.GetValue<int>()),
            value => UpdateIfChanged(LinkQuality, checked((byte)value.GetValue<int>()), UpdateLinkQuality));
        map.LumiMqtt("8.0.2006", "chip_temperature",
            value => UpdateChipTemperature(value.ReadByte()),
            value => ChipTemperature = checked((byte)value.GetValue<int>()),
            value => UpdateIfChanged(ChipTemperature, checked((byte)value.GetValue<int>()), UpdateChipTemperature));
    }
    /// <summary>Sets the detector sensitivity mode.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public async Task SetSensitivityAsync(SensitivityMode mode, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await SendWriteCommandAsync((int)mode, cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Starts the self-test of the detector.</summary>
    /// <remarks>The token cancels waiting for the gateway connection and for the send; a command that has been sent cannot be recalled.</remarks>
    public async Task RunSelfTestAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await SendWriteCommandAsync(SELF_TEST_MAGIC_NUMBER, cancellationToken).ConfigureAwait(false);
    }

    private void ReportSensitivity(int value) => _ = ReportSensitivityAsync(value);

    private async Task ReportSensitivityAsync(int value)
    {
        await RaiseEventAsync(nameof(OnSmokeSensitivityModeChangedAsync), OnSmokeSensitivityModeChangedAsync, (SensitivityMode)value).ConfigureAwait(false);
    }

    private async Task SendWriteCommandAsync(int value, CancellationToken cancellationToken)
    {
        var transport = RequireZigBee($"Device '{DeviceId}' accepts commands only on Lumi MQTT gateways (Multimode Gateway, Aqara Hub E1).");
        await transport.SendWriteCommandAsync(DeviceId, SMOKE_MODE_RES_NAME, value, cancellationToken).ConfigureAwait(false);
    }


    private void UpdateAlarm(bool alarm)
    {
        var repeated = HasKnownState && Alarm == alarm;
        Alarm = alarm;
        HasKnownState = true;
        if (AppliesReadAnswer && repeated) return;

        if (alarm)
            RaiseEvent(nameof(OnAlarmAsync), OnAlarmAsync);
        else
            RaiseEvent(nameof(OnAlarmStoppedAsync), OnAlarmStoppedAsync);
    }

    private void UpdateSmokeDensity(int value) => SetAndRaise(nameof(OnSmokeDensityChangeAsync), SmokeDensity, () => SmokeDensity = value, OnSmokeDensityChangeAsync);

    private void UpdateLinkQuality(byte value) =>
        SetAndRaise(nameof(OnLinkQualityChangeAsync), LinkQuality, () => LinkQuality = value, OnLinkQualityChangeAsync);

    private void UpdateChipTemperature(byte value) =>
        SetAndRaise(nameof(OnChipTemperatureChangeAsync), ChipTemperature, () => ChipTemperature = value, OnChipTemperatureChangeAsync);

    private void UpdateVoltage(float value) => SetAndRaise(nameof(OnVoltageChangeAsync), Voltage, () => Voltage = value, OnVoltageChangeAsync);



    /// <inheritdoc/>
    public override string ToString()
    {
        if (IsInitializedFor(DeviceProtocol.XiaomiGateway2))
            return $"Device: {MARKET_MODEL} {Model ?? XIAOMI_GATEWAY2_MODEL} {DeviceId}, Voltage: {Voltage}V, Alarm: {Alarm}, Smoke density: {SmokeDensity}";

        if (IsInitializedFor(DeviceProtocol.LumiMqtt))
            return $"Device: {MARKET_MODEL} {Model ?? LUMI_MQTT_MODEL} {DeviceId}, Alarm: {Alarm}, Smoke density: {SmokeDensity}, " +
                   $"ChipTemperature: {ChipTemperature}°C, LinkQuality: {LinkQuality}";

        return $"Device: {MARKET_MODEL} {DeviceId}";
    }
}
