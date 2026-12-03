using MiHomeLib.Protocols;
using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace MiHomeLib.Devices;

/// <summary>RTCGQ02LM BLE motion and light sensor used by Lumi MQTT gateways.</summary>
[ProtocolDeviceModel(DeviceProtocol.LumiBle, MODEL, PDID)]
public sealed class XiaomiSmartHumanBodySensor2 : ProtocolMappedDeviceBase, IProtocolMappedBleDevice, IBatteryPowered
{
    public const string MARKET_MODEL = "RTCGQ02LM";
    public const string MODEL = "lumi.motion.bmgl01";
    public enum MotionState
    {
        Unknown = -1,
        MotionWithoutLight = 0,
        MotionWithLight = 100,
    }
    public enum NoMotionState
    {   // Only these intervals are exposed by the sensor
        Idle120Seconds = 120,
        Idle300Seconds = 300,
    }
    public enum LightState
    {
        Unknown = -1,
        LightOff = 0,
        LightOn = 1,
    }
    public const int PDID = 2701;
    private const int MOTION_EID = 15;
    private const int LIGHT_EID = 4120;
    private const int IDLE_TIME_EID = 4119;
    public MotionState Motion { get; private set; } = MotionState.Unknown;
    /// <summary>Raised only when the reported motion state changes; the previous and the new states are passed in <see cref="ValueChange{T}"/>.</summary>
    public event Func<ValueChange<MotionState>, Task> OnMotionDetectedAsync = (_) => Task.CompletedTask;
    public LightState Light { get; private set; } = LightState.Unknown;
    /// <summary>Raised only when light changes; the previous and the new states are passed in <see cref="ValueChange{T}"/>.</summary>
    public event Func<ValueChange<LightState>, Task> OnLightChangeAsync = (_) => Task.CompletedTask;
    /// <summary>
    /// Raised on every idle-time report with the previous and the reported duration in <see cref="ValueChange{T}"/>.
    /// The previous duration is 0 until the first report.
    /// </summary>
    public event Func<ValueChange<NoMotionState>, Task> OnNoMotionDetectedAsync = (_) => Task.CompletedTask;
    private NoMotionState _noMotion;
    private bool _hasBatteryReport;
    public override string DeviceId { get; }
    public string? Mac { get; private set; }
    public byte BatteryPercent { get; private set; }

    /// <summary>Raised on every battery report; the previous and the new values are passed in <see cref="ValueChange{T}"/>.</summary>
    public event Func<ValueChange<byte>, Task> OnBatteryPercentChangeAsync = _ => Task.CompletedTask;

    public XiaomiSmartHumanBodySensor2(string deviceId, ILoggerFactory loggerFactory) : base(loggerFactory)
    {
        DeviceId = deviceId;
    }

    void IProtocolMappedBleDevice.SetMacAddress(string mac) => Mac = mac;

    private protected override void ConfigureProtocolMap(ProtocolDeviceMap map)
    {
        map.LumiBle(MOTION_EID, data =>
        {
            var code = BleValueDecoder.DecodeUnsignedLittleEndian(data.ReadString(), 3);
            var motion = code switch
            {
                0 => MotionState.MotionWithoutLight,
                256 => MotionState.MotionWithLight,
                _ => MotionState.Unknown
            };
            if (motion == Motion) return;
            SetAndRaise(nameof(OnMotionDetectedAsync), Motion, () => Motion = motion, OnMotionDetectedAsync);
        });
        map.LumiBle(LIGHT_EID, data =>
        {
            var code = BleValueDecoder.DecodeByte(data.ReadString(), "a light state");
            var light = code switch { 0 => LightState.LightOff, 1 => LightState.LightOn, _ => LightState.Unknown };
            if (light == Light) return;
            SetAndRaise(nameof(OnLightChangeAsync), Light, () => Light = light, OnLightChangeAsync);
        });
        map.LumiBle(IDLE_TIME_EID, data =>
        {
            var seconds = BleValueDecoder.DecodeUnsignedLittleEndian(data.ReadString(), 4);
            SetAndRaise(nameof(OnNoMotionDetectedAsync), _noMotion, () => _noMotion = (NoMotionState)seconds, OnNoMotionDetectedAsync);
        });
        map.LumiBle(4106, data =>
        {
            var battery = BleValueDecoder.DecodeByte(data.ReadString(), "a battery value");
            SetAndRaise(nameof(OnBatteryPercentChangeAsync), BatteryPercent,
                () => { BatteryPercent = battery; _hasBatteryReport = true; return BatteryPercent; },
                OnBatteryPercentChangeAsync);
        });
    }

    public override string ToString()
    {
        var battery = _hasBatteryReport ? $"{BatteryPercent}%" : "Unknown";
        return GetBaseInfo(MARKET_MODEL, MODEL) + $"Mac: {Mac}, Motion: {Motion}, Light: {Light}, BatteryPercent: {battery}";
    }
}
