using MiHomeLib.MiioDevices.Internal;
using System.Threading;
using System.Threading.Tasks;
// Partial support for this device has been implemented on top of https://home.miot-spec.com/spec/ijai.vacuum.v18
// Your contributions are appreciated
using System;
using System.Linq;

namespace MiHomeLib.MiioDevices;

public sealed class XiaomiRobotVacuumMop3C : MiotGenericDevice
{
    public const string MARKET_MODEL = "B106CN";
    public const string MODEL = "ijai.vacuum.v18";

    public enum Status
    {
        Sleep = 0,
        Idle = 1,
        Paused = 2,
        GoCharging = 3,
        Charging = 4,
        Sweeping = 5,
        SweepingAndMopping = 6,
        Mopping = 7,
        Upgrading = 8,
    }
    public enum CleaningMode
    {
        Sweep = 0,
        SweepAndMop = 1,
        Mop = 2,
    }
    public enum SweepType
    {
        Global = 0,
        Mop = 1,
        Edge = 2,
        Area = 3,
        Point = 4,
        Remote = 5,
        Explore = 6,
        Room = 7,
        Floor = 8,
    }
    public enum CleaningType
    {
        GlobalSweep = 1,
        OnlySweep = 3,
        SweepAndMop = 5,
        OnlyMop = 6
    }
    
    // Initialize requests from Random value in order to avoid overlapping requests with the same id    
    public XiaomiRobotVacuumMop3C(string ip, string token) : this(new MiioTransport(ip, token)) { }

    /// <summary>Creates a device with the supplied connection settings. The constructor makes no network requests; the connection is made by the first call that needs it.</summary>
    public XiaomiRobotVacuumMop3C(MiioDeviceOptions options) : this(ConnectionOptions.CreateMiio(options)) { }

    internal XiaomiRobotVacuumMop3C(IMiioTransport transport) : base("", transport) {}

    /// <summary>A snapshot of robot state, battery, cleaning mode, sweep type and voice level.</summary>
    public sealed record DeviceStatus(Status State, ushort BatteryPercent, CleaningMode CleaningMode,
        SweepType SweepType, ushort VoiceLevel);


    /// <summary>Reads the state, battery level, cleaning mode, sweep type and voice level in one request.</summary>
    public async Task<DeviceStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var values = await GetMiotPropertiesAsync([(2, 1), (3, 1), (2, 4), (2, 8), (4, 2)], cancellationToken: cancellationToken).ConfigureAwait(false);
        return MiioResponseReader.ConvertValue(() => new DeviceStatus(
            (Status)ushort.Parse(values[0], System.Globalization.CultureInfo.InvariantCulture),
            ushort.Parse(values[1], System.Globalization.CultureInfo.InvariantCulture),
            (CleaningMode)short.Parse(values[2], System.Globalization.CultureInfo.InvariantCulture),
            (SweepType)ushort.Parse(values[3], System.Globalization.CultureInfo.InvariantCulture),
            ushort.Parse(values[4], System.Globalization.CultureInfo.InvariantCulture)), "Unable to read Mop 3C status");
    }


    /// <summary>Reads the battery level in percent.</summary>
    public async Task<ushort> GetBatteryPercentAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(3, 1, value => ushort.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Reads the current state of the vacuum.</summary>
    public async Task<Status> GetStateAsync(CancellationToken cancellationToken = default) => (Status)await ReadMiotValueAsync(2, 1, value => ushort.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Sets the cleaning mode.</summary>
    public async Task SetCleaningModeAsync(CleaningMode cleaningMode, CancellationToken cancellationToken = default)
    {
        ValidateEnum(cleaningMode, nameof(cleaningMode));
        await SetMiotPropertyAsync(2, 4, cleaningMode, cancellationToken: cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Reads the cleaning mode.</summary>
    public async Task<CleaningMode> GetCleaningModeAsync(CancellationToken cancellationToken = default) => (CleaningMode)await ReadMiotValueAsync(2, 4, value => short.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Sets the sweep type.</summary>
    public async Task SetSweepTypeAsync(SweepType sweepType, CancellationToken cancellationToken = default)
    {
        ValidateEnum(sweepType, nameof(sweepType));
        await SetMiotPropertyAsync(2, 8, sweepType, cancellationToken: cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Reads the sweep type.</summary>
    public async Task<SweepType> GetSweepTypeAsync(CancellationToken cancellationToken = default) => (SweepType)await ReadMiotValueAsync(2, 8, value => ushort.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Makes the vacuum signal its location; the command is sent once and is not repeated on a lost answer.</summary>
    public async Task FindMeAsync(CancellationToken cancellationToken = default) => await SetMiotPropertyOnceAsync(4, 1, cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Starts cleaning of the given type.</summary>
    public async Task StartCleaningAsync(CleaningType ct, CancellationToken cancellationToken = default)
    {
        ValidateEnum(ct, nameof(ct));
        await CallMiotActionAsync(2, (int)ct, cancellationToken: cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Stops cleaning.</summary>
    public async Task StopCleaningAsync(CancellationToken cancellationToken = default) => await CallMiotActionAsync(2, 2, cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Sends the vacuum back to its dock.</summary>
    public async Task GoHomeAsync(CancellationToken cancellationToken = default) => await CallMiotActionAsync(3, 1, cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Sets the voice volume, 0–10.</summary>
    public async Task SetVoiceLevelAsync(ushort level, CancellationToken cancellationToken = default)
    {
        if (level < 0 || level > 10) throw new ArgumentOutOfRangeException(nameof(level));

        await SetMiotPropertyAsync(4, 2, level, cancellationToken: cancellationToken).ConfigureAwait(false);
    }


    /// <summary>Reads the voice volume.</summary>
    public async Task<ushort> GetVoiceLevelAsync(CancellationToken cancellationToken = default) => await ReadMiotValueAsync(4, 2, value => ushort.Parse(value, System.Globalization.CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Reads the do-not-disturb settings: whether the mode is enabled and its start and end time.</summary>
    public async Task<NoDisturbingSettings> GetDndSettingsAsync(CancellationToken cancellationToken = default)
    {
        var str = (await GetMiotPropertyAsync(12, 7, cancellationToken: cancellationToken).ConfigureAwait(false));
        const string operation = "Unable to read DND settings (12/7)";
        str = str.Trim();
        if (str.Length < 2 || str[0] != '[' || str[str.Length - 1] != ']')
            throw new InvalidOperationException($"{operation}: expected a bracketed list.");
        var parts = str.Substring(1, str.Length - 2).Split(',');
        if (parts.Length != 5) throw new InvalidOperationException($"{operation}: expected five values.");
        var arr = MiioResponseReader.ConvertValue(() => parts.Select(x => short.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray(), operation);
        return new NoDisturbingSettings
        {
            IsNoDisturbingEnabled = arr[0] == 1,
            DndStartingHour = arr[1],
            DndStartingMinute = arr[2],
            DndEndingHour = arr[3],
            DndEndingMinute = arr[4]
        };
    }


    /// <summary>Reads the remaining life of the side brush, main brush, HEPA filter and mop in percent and hours.</summary>
    public async Task<SweepConsumables> GetConsumablesAsync(CancellationToken cancellationToken = default)
    {
        var values = (await GetMiotPropertiesAsync([(7, 8), (7, 9), (7, 10), (7, 11), (7, 12), (7, 13), (7, 14), (7, 15)], cancellationToken: cancellationToken).ConfigureAwait(false));

        return MiioResponseReader.ConvertValue(() => new SweepConsumables()
        {
            SideBrushLifePercent = ushort.Parse(values[0], System.Globalization.CultureInfo.InvariantCulture),
            SideBrushLifeHours = uint.Parse(values[1], System.Globalization.CultureInfo.InvariantCulture),
            MainBrushLifePercent = ushort.Parse(values[2], System.Globalization.CultureInfo.InvariantCulture),
            MainBrushLifeHours = uint.Parse(values[3], System.Globalization.CultureInfo.InvariantCulture),
            HepaFilterLifePercent = ushort.Parse(values[4], System.Globalization.CultureInfo.InvariantCulture),
            HepaFilterLifeHours = uint.Parse(values[5], System.Globalization.CultureInfo.InvariantCulture),
            MopLifePercent = ushort.Parse(values[6], System.Globalization.CultureInfo.InvariantCulture),
            MopLifeHours = uint.Parse(values[7], System.Globalization.CultureInfo.InvariantCulture)
        }, "Unable to read sweep consumables (7/8-15)");
    }
    
    public override string ToString() => GetDeviceInfo(MARKET_MODEL, MODEL);
    
    public sealed class NoDisturbingSettings
    {
        public bool IsNoDisturbingEnabled { get; internal set; }
        public int DndStartingHour { get; internal set; }
        public int DndStartingMinute { get; internal set; }
        public int DndEndingHour { get; internal set; }
        public int DndEndingMinute { get; internal set; }
    }
    public sealed class SweepConsumables
    {    
        public uint SideBrushLifeHours { get; internal set; }
        public ushort SideBrushLifePercent { get; internal set; }
        public ushort MainBrushLifePercent { get; internal set; }
        public uint MainBrushLifeHours { get; internal set; }
        public ushort HepaFilterLifePercent { get; internal set; }
        public uint HepaFilterLifeHours { get; internal set; }
        public ushort MopLifePercent { get; internal set; }
        public uint MopLifeHours { get; internal set; }
    }
}
