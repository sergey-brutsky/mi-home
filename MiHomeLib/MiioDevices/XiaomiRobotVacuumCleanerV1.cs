using MiHomeLib.MiioDevices.Internal;
using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MiHomeLib.MiioDevices;

/// <summary>First-generation Xiaomi robot vacuum controlled over miIO.</summary>
public sealed class XiaomiRobotVacuumCleanerV1 : MiioDevice
{
    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "SDJQR02RR";
    /// <summary>Model ID reported by the device.</summary>
    public const string MODEL = "rockrobo.vacuum.v1";
    
    /// <summary>Operating states reported by the vacuum.</summary>
    public enum Status
    {
        /// <summary>An undocumented state reported by the vacuum.</summary>
        Unknown1 = 1,
        /// <summary>Charger disconnected.</summary>
        ChargerDisconnected = 2,
        /// <summary>Waiting for a command.</summary>
        Idle = 3,
        /// <summary>An undocumented state reported by the vacuum.</summary>
        Unknown2 = 4,
        /// <summary>Cleaning.</summary>
        Cleaning = 5,
        /// <summary>Returning to the dock.</summary>
        ReturningHome = 6,
        /// <summary>Under manual control.</summary>
        ManualMode = 7,
        /// <summary>Charging the battery.</summary>
        Charging = 8,
        /// <summary>An undocumented state reported by the vacuum.</summary>
        Unknown3 = 9,
        /// <summary>Operation is paused.</summary>
        Paused = 10,
        /// <summary>Cleaning a spot.</summary>
        SpotCleaning = 11,
        /// <summary>An error has been reported.</summary>
        Error = 12,
        /// <summary>An undocumented state reported by the vacuum.</summary>
        Unknown4 = 13,
        /// <summary>Installing an update.</summary>
        Updating = 14,
    };
    

    /// <summary>Creates a device with the specified IP address and miIO token.</summary>
    public XiaomiRobotVacuumCleanerV1(string ip, string token): base(new MiioTransport(ip, token)) {}

    /// <summary>Creates a device with the supplied connection settings. From 4.0, network requests are deferred until needed.</summary>
    public XiaomiRobotVacuumCleanerV1(MiioDeviceOptions options) : base(ConnectionOptions.CreateMiio(options)) {}

    internal XiaomiRobotVacuumCleanerV1(IMiioTransport transport) : base(transport) { }

    /// <summary>A snapshot from one get_status request. Cleaning time is in seconds and area is in square metres.</summary>
    public sealed record DeviceStatus(Status State, int BatteryPercent, int FanPower, int CleaningSeconds, float CleanedAreaSquareMeters);


    /// <summary>Reads the current status of the vacuum.</summary>
    public async Task<DeviceStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var response = await RequestArrayAsync("get_status", cancellationToken, "").ConfigureAwait(false);
        const string operation = "Unable to read vacuum status";
        using var document = MiioResponseReader.Parse(response, operation);
        var status = MiioResponseReader.First(document.RootElement.GetProperty("result"), operation);
        if (status.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException($"{operation}: expected a status object.");

        int ReadInteger(string property)
        {
            if (!status.TryGetProperty(property, out var value) ||
                !int.TryParse(value.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
                throw new InvalidOperationException($"{operation}: missing or invalid '{property}'.");
            return number;
        }

        return new DeviceStatus((Status)ReadInteger("state"), ReadInteger("battery"), ReadInteger("fan_power"),
            ReadInteger("clean_time"), (float)ReadInteger("clean_area") / 1_000_000);
    }

    /// <summary>Model and address of the device. Makes no request; use <see cref="GetStatusAsync"/> for the state.</summary>
    public override string ToString() => $"Model: {MARKET_MODEL} {MODEL}, Ip: {_miioTransport.Ip}";



    /// <summary>
    /// This will make a robot to give a voice
    /// </summary>
    public async Task FindMeAsync(CancellationToken cancellationToken = default)
    {
        var response = await RequestArrayAsync("find_me", cancellationToken, "").ConfigureAwait(false);
        CheckMessage(response, "Unable to find mi robot");
    }


    /// <summary>
    /// Tell the robot to go to the base station
    /// </summary>
    public async Task GoHomeAsync(CancellationToken cancellationToken = default)
    {
        var resp1 = await RequestArrayAsync("app_pause", cancellationToken, "").ConfigureAwait(false);
        CheckMessage(resp1, "Unable to tell the robot to go to the base station");
        var resp2 = await RequestArrayAsync("app_charge", cancellationToken, "").ConfigureAwait(false);
        CheckMessage(resp2, "Unable to tell the robot to go to the base station");
    }


    /// <summary>
    /// Tell the robot to start cleaning
    /// </summary>
    public async Task StartCleaningAsync(CancellationToken cancellationToken = default)
    {
        var response = await RequestArrayAsync("app_start", cancellationToken, "").ConfigureAwait(false);
        CheckMessage(response, "Unable to tell the robot to start cleaning");
    }


    /// <summary>
    /// Tell the robot to stop cleaning
    /// </summary>
    public async Task StopCleaningAsync(CancellationToken cancellationToken = default)
    {
        var response = await RequestArrayAsync("app_stop", cancellationToken, "").ConfigureAwait(false);
        CheckMessage(response, "Unable to tell the robot to stop cleaning");
    }


    /// <summary>
    /// Tell the robot to pause cleaning
    /// </summary>
    public async Task PauseAsync(CancellationToken cancellationToken = default)
    {
        var response = await RequestArrayAsync("app_pause", cancellationToken, "").ConfigureAwait(false);
        CheckMessage(response, "Unable to tell the robot to pause cleaning");
    }


    /// <summary>
    /// Tell the robot to start spot cleaning
    /// </summary>
    public async Task StartSpotCleaningAsync(CancellationToken cancellationToken = default)
    {
        var response = await RequestArrayAsync("app_spot", cancellationToken, "").ConfigureAwait(false);
        CheckMessage(response, "Unable to tell the robot to start spot cleaning");
    }
}
