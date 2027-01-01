using System.Threading;
using System.Threading.Tasks;

namespace MiHomeLib.Devices;

/// <summary>A sensor that reports temperature.</summary>
public interface ITemperatureSensor
{
    /// <summary>Most recently reported temperature in degrees Celsius.</summary>
    float Temperature { get; }
}

/// <summary>A sensor that reports relative humidity.</summary>
public interface IHumiditySensor
{
    /// <summary>Most recently reported relative humidity in percent.</summary>
    float Humidity { get; }
}

/// <summary>A sensor that reports pressure.</summary>
public interface IPressureSensor
{
    /// <summary>Most recently reported pressure.</summary>
    float Pressure { get; }
}

/// <remarks>0 until reported; Xiaomi Gateway 2 does not report it.</remarks>
public interface IBatteryPowered
{
    /// <summary>Most recently reported battery level in percent.</summary>
    byte BatteryPercent { get; }
}

/// <summary>A device that reports link quality through its gateway.</summary>
public interface ILinkQualityReporter
{
    /// <summary>Most recently reported link quality.</summary>
    byte LinkQuality { get; }
}

/// <summary>A device that reports its load power.</summary>
public interface IPowerMeter
{
    /// <summary>Most recently reported load power in watts.</summary>
    float LoadPower { get; }
}

/// <summary>The value is null while the contact state is unknown.</summary>
public interface IContactSensor
{
    /// <summary>Whether the sensor reports an open contact.</summary>
    bool? IsOpen { get; }
}

/// <summary>The value is null while the smoke state is unknown.</summary>
public interface ISmokeSensor
{
    /// <summary>Whether the sensor reports smoke.</summary>
    bool? IsSmokeDetected { get; }
}

/// <summary>A device that exposes a controllable on/off output.</summary>
public interface ISwitchable
{
    /// <summary>The value is null while the switch state is unknown.</summary>
    bool? IsOn { get; }

    /// <summary>Sends a command to turn the output on.</summary>
    Task TurnOnAsync(CancellationToken cancellationToken = default);
    /// <summary>Sends a command to turn the output off.</summary>
    Task TurnOffAsync(CancellationToken cancellationToken = default);
    /// <summary>Sends a command to switch the output to the opposite of its reported state.</summary>
    Task ToggleAsync(CancellationToken cancellationToken = default);
}
