using MiHomeLib.Protocols;
using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace MiHomeLib.Devices;

/// <summary>MCCGQ02HL BLE contact and light sensor used by Lumi MQTT gateways.</summary>
[ProtocolDeviceModel(DeviceProtocol.LumiBle, MODEL, PDID)]
public sealed class XiaomiDoorWindowSensor2 : ProtocolMappedDeviceBase, IProtocolMappedBleDevice, IBatteryPowered, IContactSensor
{
    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "MCCGQ02HL";
    /// <summary>Model ID of the device.</summary>
    public const string MODEL = "isa.magnet.dw2hl";
    /// <summary>Contact states reported by the sensor.</summary>
    public enum ContactState
    {
        /// <summary>No recognized state has been reported.</summary>
        Unknown = -1,
        /// <summary>The contact is open.</summary>
        Open = 0,
        /// <summary>The contact is closed.</summary>
        Closed = 1,
        // To configure timeout, connect to the device via bluetooth and configure timeout in the
        // mobile application
        /// <summary>The contact remained open past the configured timeout.</summary>
        NotClosedAfterConfiguredTimeout = 2,
    }
    /// <summary>Ambient light states reported by the sensor.</summary>
    public enum LightState
    {
        /// <summary>No recognized state has been reported.</summary>
        Unknown = -1,
        /// <summary>Light was not detected.</summary>
        NoLight = 0,
        /// <summary>Light was detected.</summary>
        LightDiscovered = 1,
    }
    /// <summary>Product ID used in gateway discovery.</summary>
    public const int PDID = 2443;
    private const int CONTACT_EID = 4121;
    private const int LIGHT_EID = 4120;
    private bool _hasBatteryReport;
    /// <inheritdoc/>
    public override string DeviceId { get; }
    /// <summary>MAC address supplied by discovery, or null until known.</summary>
    public string? Mac { get; private set; }
    /// <inheritdoc/>
    public byte BatteryPercent { get; private set; }
    bool? IContactSensor.IsOpen => Contact switch
    {
        ContactState.Open or ContactState.NotClosedAfterConfiguredTimeout => true,
        ContactState.Closed => false,
        _ => null,
    };

    /// <summary>Raised on every battery report, including unchanged values.</summary>
    public event Func<ValueChange<byte>, Task> OnBatteryPercentChangeAsync = _ => Task.CompletedTask;

    /// <summary>Creates the device with its identifier and logger factory.</summary>
    public XiaomiDoorWindowSensor2(string deviceId, ILoggerFactory loggerFactory) : base(loggerFactory)
    {
        DeviceId = deviceId;
    }

    void IProtocolMappedBleDevice.SetMacAddress(string mac) => Mac = mac;

    private protected override void ConfigureProtocolMap(ProtocolDeviceMap map)
    {
        map.LumiBle(CONTACT_EID, value =>
        {
            var code = BleValueDecoder.DecodeByte(value.ReadString(), "a sensor value");
            var contact = Enum.IsDefined(typeof(ContactState), (int)code) ? (ContactState)code : ContactState.Unknown;
            if (contact == Contact) return;

            SetAndRaise(nameof(OnContactChangeAsync), Contact, () => Contact = contact, OnContactChangeAsync);
        });
        map.LumiBle(LIGHT_EID, value =>
        {
            var code = BleValueDecoder.DecodeByte(value.ReadString(), "a sensor value");
            var light = Enum.IsDefined(typeof(LightState), (int)code) ? (LightState)code : LightState.Unknown;
            if (light == Light) return;

            SetAndRaise(nameof(OnLightChangeAsync), Light, () => Light = light, OnLightChangeAsync);
        });
        map.LumiBle(4106, value =>
        {
            var battery = BleValueDecoder.DecodeByte(value.ReadString(), "a sensor value");
            SetAndRaise(nameof(OnBatteryPercentChangeAsync), BatteryPercent, () =>
            {
                BatteryPercent = battery;
                _hasBatteryReport = true;
                return BatteryPercent;
            }, OnBatteryPercentChangeAsync);
        });
    }

    /// <summary>Most recently reported contact state.</summary>
    public ContactState Contact { get; private set; } = ContactState.Unknown;
    /// <summary>Raised only when contact changes.</summary>
    public event Func<ValueChange<ContactState>, Task> OnContactChangeAsync = (_) => Task.CompletedTask;
    /// <summary>Most recently reported light state.</summary>
    public LightState Light { get; private set; } = LightState.Unknown;
    /// <summary>Raised only when light changes.</summary>
    public event Func<ValueChange<LightState>, Task> OnLightChangeAsync = (_) => Task.CompletedTask;
    /// <inheritdoc/>
    public override string ToString()
    {
        var battery = _hasBatteryReport ? $"{BatteryPercent}%" : "Unknown";
        return GetBaseInfo(MARKET_MODEL, MODEL) + $"Mac: {Mac}, " +
                $"Contact: {Contact}, " +
                $"Light: {Light}, " +
                $"Battery Percent: {battery} ";
    }
}
