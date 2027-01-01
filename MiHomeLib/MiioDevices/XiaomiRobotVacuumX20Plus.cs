using MiHomeLib.Helpers;
using MiHomeLib.MiioDevices.Internal;
// MIoT specification https://home.miot-spec.com/spec/xiaomi.vacuum.c102gl

using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System;

namespace MiHomeLib.MiioDevices;

/// <summary>Xiaomi Robot Vacuum X20 Plus and its docking station controlled over MIoT.</summary>
public sealed class XiaomiRobotVacuumX20Plus : MiotGenericDevice
{
    #region Types and snapshots

    /// <summary>Operating states reported by the X20 Plus.</summary>
    public enum VacuumState
    {
        /// <summary>Sweeping.</summary>
        Sweeping = 1,
        /// <summary>Waiting for a command.</summary>
        Idle = 2,
        /// <summary>Operation is paused.</summary>
        Paused = 3,
        /// <summary>The robot is in an error state.</summary>
        Error = 4,
        /// <summary>Returning to the dock.</summary>
        ReturningToDock = 5,
        /// <summary>Charging the battery.</summary>
        Charging = 6,
        /// <summary>Mopping.</summary>
        Mopping = 7,
        /// <summary>Drying the mop pads.</summary>
        Drying = 8,
        /// <summary>Washing the mop pads.</summary>
        WashingMop = 9,
        /// <summary>Returning to the dock to wash the mop pads.</summary>
        ReturningToWash = 10,
        /// <summary>Building a map.</summary>
        BuildingMap = 11,
        /// <summary>Sweeping and mopping.</summary>
        SweepingAndMopping = 12,
        /// <summary>Battery charging has completed.</summary>
        ChargingCompleted = 13,
        /// <summary>Installing a firmware update.</summary>
        Upgrading = 14,
        /// <summary>Checking the water supply.</summary>
        WaterInspecting = 19,
        /// <summary>Mop washing is paused.</summary>
        WashingPaused = 21,
        /// <summary>Collecting dust at the station.</summary>
        CollectingDust = 22,
        /// <summary>Cleaning in remote mode.</summary>
        RemoteCleaning = 23
    }

    /// <summary>Charging states reported by the robot.</summary>
    public enum ChargingState
    {
        /// <summary>Charging the battery.</summary>
        Charging = 1,
        /// <summary>The battery is not charging.</summary>
        NotCharging = 2,
        /// <summary>Returning to the dock.</summary>
        ReturningToDock = 5
    }
    /// <summary>Suction modes supported by the robot.</summary>
    public enum SuctionMode
    {
        /// <summary>Silent suction mode.</summary>
        Silent = 0,
        /// <summary>Standard suction mode.</summary>
        Standard = 1,
        /// <summary>Strong suction mode.</summary>
        Strong = 2,
        /// <summary>Maximum suction mode.</summary>
        Max = 3
    }
    /// <summary>Water levels supported for mopping.</summary>
    public enum WaterLevel
    {
        /// <summary>Low water level.</summary>
        Low = 1,
        /// <summary>Medium water level.</summary>
        Medium = 2,
        /// <summary>High water level.</summary>
        High = 3
    }
    /// <summary>Consumables that the robot tracks.</summary>
    public enum ConsumableType
    {
        /// <summary>Main brush.</summary>
        MainBrush = 9,
        /// <summary>Side brush.</summary>
        SideBrush = 10,
        /// <summary>Filter.</summary>
        Filter = 11,
        /// <summary>Mop.</summary>
        Mop = 18
    }

    /// <summary>A fresh status snapshot. Area retains the device's reported units; work, task and station codes retain unknown values.</summary>
    public sealed record DeviceStatus(VacuumState State, byte FaultCode, byte BatteryPercent,
        ChargingState Charging, uint WorkMode, uint TaskStatus, uint CleaningMinutes,
        uint CleaningArea, byte WashStation, ushort DryingMinutesLeft);

    /// <summary>Remaining consumable life in hours and percent.</summary>
    public sealed record Consumable(ushort RemainingHours, byte RemainingPercent);
    /// <summary>Remaining life of the brushes, filter and mop.</summary>
    /// <param name="MainBrush">Main brush life.</param>
    /// <param name="SideBrush">Side brush life.</param>
    /// <param name="Filter">Filter life.</param>
    /// <param name="Mop">Mop life.</param>
    public sealed record ConsumablesInfo(Consumable MainBrush, Consumable SideBrush, Consumable Filter, Consumable Mop);

    /// <summary>Lifetime counters. The first-clean value and areas retain the device's numeric representation.</summary>
    public sealed record CleaningStatistics(uint FirstCleaningTimestamp, uint TotalCleaningMinutes,
        uint TotalCleaningCount, uint TotalCleaningArea);

    /// <summary>Times use the robot's configured time zone.</summary>
    public sealed record DndSettings(bool Enabled, TimeSpan StartTime, TimeSpan EndTime);
    /// <summary>Current settings read from the X20 Plus.</summary>
    /// <param name="Suction">Suction mode.</param>
    /// <param name="Water">Water level.</param>
    /// <param name="ResumeAfterCharging">Whether cleaning resumes after charging.</param>
    /// <param name="CarpetBoost">Whether carpet boost is enabled.</param>
    /// <param name="ChildLock">Whether child lock is enabled.</param>
    /// <param name="Volume">Speaker volume.</param>
    /// <param name="DoNotDisturb">Do-not-disturb settings.</param>
    /// <param name="TimeZone">Configured time zone.</param>
    public sealed record DeviceSettings(SuctionMode Suction, WaterLevel Water, bool ResumeAfterCharging,
        bool CarpetBoost, bool ChildLock, byte Volume, DndSettings DoNotDisturb, string TimeZone);

    /// <summary>A property value or its protocol error. Values retain the firmware's string representation.</summary>
    public sealed record DiagnosticProperty(int ServiceId, int PropertyId, string Name, string? Value, string? Error)
    {
        /// <summary>Whether the property was read without a protocol error.</summary>
        public bool IsAvailable => Error is null;
    }

    /// <summary>One short map segment ID and its cleaning parameters. Order follows the input list.</summary>
    public sealed record RoomSelection(int RoomId, int RepeatCount = 1,
        SuctionMode Suction = SuctionMode.Standard, WaterLevel Water = WaterLevel.Medium);

    /// <summary>Firmware-specific timer-clean data preserved verbatim, together with the robot's time zone.</summary>
    public sealed record CleaningSchedule(string Data, string TimeZone);
    /// <summary>Voice packet information reported by the robot.</summary>
    /// <param name="PacketId">Identifier of the voice packet.</param>
    /// <param name="State">Voice packet state reported by the firmware.</param>
    /// <param name="Progress">Voice packet progress reported by the firmware.</param>
    public sealed record VoiceSettings(string PacketId, string? State, int Progress);

    #endregion

    #region Constants and construction

    /// <summary>Market model.</summary>
    public const string MARKET_MODEL = "X20 Plus";
    /// <summary>Model ID reported by the device.</summary>
    public const string MODEL = "xiaomi.vacuum.c102gl";
    private const int VACUUM_SIID = 2;
    private const int START_SWEEP_AIID = 1;
    private const int PAUSE_AIID = 2;
    private const int BATTERY_SIID = 3;
    private const int START_CHARGE_AIID = 1;
    private const int VACUUM_EXTEND_SIID = 4;
    private const int STOP_CLEAN_AIID = 2;

    private const int AUDIO_SIID = 7;
    private const int POSITION_AIID = 1;

    /// <summary>Creates a device with the specified IP address and miIO token.</summary>
    public XiaomiRobotVacuumX20Plus(string ip, string token) : this(new MiioTransport(ip, token)) { }

    /// <summary>Creates a device with the supplied connection settings. The constructor makes no network requests; the connection is made by the first call that needs it.</summary>
    public XiaomiRobotVacuumX20Plus(MiioDeviceOptions options) : this(ConnectionOptions.CreateMiio(options)) { }

    internal XiaomiRobotVacuumX20Plus(IMiioTransport transport) : base("", transport) {}

    #endregion

    #region Basic commands


    /// <summary>Starts cleaning.</summary>
    public async Task StartCleaningAsync(CancellationToken cancellationToken = default) => await CallMiotActionAsync(VACUUM_SIID, START_SWEEP_AIID, cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Stops cleaning.</summary>
    public async Task StopCleaningAsync(CancellationToken cancellationToken = default) => await CallMiotActionAsync(VACUUM_EXTEND_SIID, STOP_CLEAN_AIID, cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Pauses cleaning.</summary>
    public async Task PauseAsync(CancellationToken cancellationToken = default) => await CallMiotActionAsync(VACUUM_SIID, PAUSE_AIID, cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Sends the vacuum back to its dock to charge.</summary>
    public async Task GoHomeAsync(CancellationToken cancellationToken = default) => await CallMiotActionAsync(BATTERY_SIID, START_CHARGE_AIID, cancellationToken: cancellationToken).ConfigureAwait(false);


    /// <summary>Makes the vacuum signal its location.</summary>
    public async Task FindMeAsync(CancellationToken cancellationToken = default) => await CallMiotActionAsync(AUDIO_SIID, POSITION_AIID, cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <inheritdoc/>
    public override string ToString() => GetDeviceInfo(MARKET_MODEL, MODEL);

    #endregion

    #region Status and diagnostics


    /// <summary>Reads the state, fault code, battery, charging state, work mode, task status, cleaning time and area, wash station state and remaining drying time in one request.</summary>
    public async Task<DeviceStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var values = await GetMiotPropertiesAsync([(2, 1), (2, 2), (3, 1), (3, 2), (4, 1),
            (4, 7), (4, 2), (4, 3), (4, 25), (2, 5)], cancellationToken: cancellationToken).ConfigureAwait(false);
        return MiioResponseReader.ConvertValue(() => new DeviceStatus(
            (VacuumState)Byte(values[0]), Byte(values[1]), Byte(values[2]),
            (ChargingState)Byte(values[3]), UInt(values[4]), UInt(values[5]),
            UInt(values[6]), UInt(values[7]), Byte(values[8]), UShort(values[9])), "Unable to read X20+ status");
    }


    /// <summary>Reads the remaining hours and percent of the main brush, side brush, filter and mop in one request.</summary>
    public async Task<ConsumablesInfo> GetConsumablesAsync(CancellationToken cancellationToken = default)
    {
        var values = await GetMiotPropertiesAsync([(9, 1), (9, 2), (10, 1), (10, 2),
            (11, 2), (11, 1), (18, 2), (18, 1)], cancellationToken: cancellationToken).ConfigureAwait(false);
        return MiioResponseReader.ConvertValue(() => new ConsumablesInfo(
            new Consumable(UShort(values[0]), Byte(values[1])),
            new Consumable(UShort(values[2]), Byte(values[3])),
            new Consumable(UShort(values[4]), Byte(values[5])),
            new Consumable(UShort(values[6]), Byte(values[7]))), "Unable to read X20+ consumables");
    }


    /// <summary>Reads the time of the first cleaning and the total cleaning time, count and area.</summary>
    public async Task<CleaningStatistics> GetCleaningStatisticsAsync(CancellationToken cancellationToken = default)
    {
        var values = await GetMiotPropertiesAsync([(12, 1), (12, 2), (12, 3), (12, 4)], cancellationToken: cancellationToken).ConfigureAwait(false);
        return MiioResponseReader.ConvertValue(() => new CleaningStatistics(UInt(values[0]), UInt(values[1]),
            UInt(values[2]), UInt(values[3])), "Unable to read X20+ cleaning statistics");
    }


    /// <summary>Reads a set of diagnostic properties; each one carries its value or the error the device returned for it.</summary>
    public async Task<IReadOnlyList<DiagnosticProperty>> GetDiagnosticsAsync(CancellationToken cancellationToken = default)
    {
        var properties = new (int Service, int Property, string Name)[]
        {
            (4, 4, "cleaning-mode"), (4, 6, "waterbox-status"), (4, 14, "serial-number"),
            (4, 16, "clean-rags-tip"), (4, 17, "keep-sweeper-time"), (4, 18, "faults"),
            (4, 19, "nation-matched"), (4, 20, "relocation-status"), (4, 21, "laser-switch"),
            (4, 23, "clean-setting"), (4, 24, "stop-map"), (4, 26, "custom-enable"),
            (4, 28, "sensitivity"), (4, 29, "mop-way"), (4, 30, "clean-cancel"),
            (4, 31, "y-clean"), (4, 32, "electric-water"), (4, 33, "carpet-recognition"),
            (4, 34, "smart-wash-switch"), (4, 35, "warn-status"), (4, 36, "carpet-excape"),
            (4, 37, "clean-fluid-switch"), (4, 38, "capability"), (4, 39, "save-water-tips"),
            (4, 40, "drying-time"), (4, 41, "no-water-info"), (4, 45, "auto-install-mop"),
            (4, 46, "mop-wash-mode"), (4, 47, "clean-disable-mode"), (4, 48, "clean-quick"),
            (4, 49, "reloc-enable"), (4, 50, "clean-switch-set"), (4, 51, "auto-water"),
            (4, 52, "mop-in-station"), (4, 53, "mop-pad-installed"), (4, 55, "dry-stop-remind"),
            (4, 56, "int-message-prompt"), (8, 4, "timer-cancel-reason")
        };
        var result = new List<DiagnosticProperty>();
        for (var offset = 0; offset < properties.Length; offset += 10)
        {
            var batch = properties.Skip(offset).Take(10).ToArray();
            try
            {
                var values = await GetMiotPropertiesAsync(batch.Select(property => (property.Service, property.Property)).ToArray(), cancellationToken: cancellationToken).ConfigureAwait(false);
                for (var i = 0; i < batch.Length; i++)
                    result.Add(new DiagnosticProperty(batch[i].Service, batch[i].Property, batch[i].Name, values[i], null));
            }
            catch (InvalidOperationException)
            {
                // A firmware may reject one optional property. Retry individually to retain the others.
                foreach (var property in batch)
                {
                    try
                    {
                        var value = await GetMiotPropertyAsync(property.Service, property.Property, cancellationToken: cancellationToken).ConfigureAwait(false);
                        result.Add(new DiagnosticProperty(property.Service, property.Property, property.Name, value, null));
                    }
                    catch (InvalidOperationException error)
                    {
                        result.Add(new DiagnosticProperty(property.Service, property.Property, property.Name, null, error.Message));
                    }
                }
            }
        }
        return result.AsReadOnly();
    }

    #endregion

    #region Cleaning and dock commands

    /// <summary>Starts dust collection at the dock.</summary>
    public Task StartDustCollectionAsync(CancellationToken cancellationToken = default) => CallMiotActionAsync(2, 4, cancellationToken: cancellationToken);

    /// <summary>Starts washing the mop at the dock.</summary>
    public Task StartMopWashingAsync(CancellationToken cancellationToken = default) => CallMiotActionAsync(2, 6, cancellationToken: cancellationToken);

    /// <summary>Starts drying the mop at the dock.</summary>
    public Task StartDryingAsync(CancellationToken cancellationToken = default) => CallMiotActionAsync(2, 8, cancellationToken: cancellationToken);

    /// <summary>Stops drying the mop.</summary>
    public Task StopDryingAsync(CancellationToken cancellationToken = default) => CallMiotActionAsync(2, 9, cancellationToken: cancellationToken);

    /// <summary>Makes the vacuum leave its dock.</summary>
    public Task EjectFromDockAsync(CancellationToken cancellationToken = default) => CallMiotActionAsync(2, 10, cancellationToken: cancellationToken);

    /// <summary>Plays a sound on the vacuum.</summary>
    public Task PlaySoundAsync(CancellationToken cancellationToken = default) => CallMiotActionAsync(7, 2, cancellationToken: cancellationToken);

    /// <summary>Resets the remaining life of the given consumable.</summary>
    public async Task ResetConsumableAsync(ConsumableType consumable, CancellationToken cancellationToken = default)
    {
        ValidateEnum(consumable, nameof(consumable));
        await CallMiotActionAsync((int)consumable, 1, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Moves the vacuum one remote-control step with the given velocity and rotation; the command is sent once and is not repeated on a lost answer.</summary>
    public async Task RemoteControlMoveStepAsync(int velocity, int rotation, bool playSound = false, CancellationToken cancellationToken = default)
    {
        var nonceBytes = new byte[2];
        using (var random = RandomNumberGenerator.Create()) random.GetBytes(nonceBytes);
        var nonce = BitConverter.ToUInt16(nonceBytes, 0) % 65535;
        var data = JsonSerializer.Serialize(new RemoteControlPayload(velocity, rotation, playSound ? "true" : "false", nonce), MiHomeJsonContext.Default.RemoteControlPayload);
        await SetMiotPropertyOnceAsync(4, 15, data, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Starts cleaning of the given rooms, each with its own repeat count, suction and water level.</summary>
    public async Task StartRoomCleaningAsync(IReadOnlyList<RoomSelection> rooms, CancellationToken cancellationToken = default)
    {
        if (rooms is null) throw new ArgumentNullException(nameof(rooms));
        var selections = rooms.ToArray();
        if (selections.Length == 0) throw new ArgumentException("At least one room is required.", nameof(rooms));
        var ids = new HashSet<int>();
        var data = new List<int[]>();
        for (var index = 0; index < selections.Length; index++)
        {
            var room = selections[index];
            if (room is null || room.RoomId <= 0 || room.RepeatCount <= 0 || !ids.Add(room.RoomId))
                throw new ArgumentException("Rooms must have unique positive IDs and a positive repeat count.", nameof(rooms));
            ValidateEnum(room.Suction, nameof(rooms));
            ValidateEnum(room.Water, nameof(rooms));
            data.Add([room.RoomId, room.RepeatCount, (int)room.Suction, (int)room.Water, index + 1]);
        }
        // c102gl firmware 4.5.6_1087 requires work-mode as well as the selects string.
        var payload = JsonSerializer.Serialize(new RoomCleaningPayload(data), MiHomeJsonContext.Default.RoomCleaningPayload);
        await CallMiotActionAsync(4, 1, cancellationToken, new MiotActionInput(1, MiioParameters.ToNode(18)), new MiotActionInput(10, MiioParameters.ToNode(payload))).ConfigureAwait(false);
    }

    /// <summary>Starts cleaning with a firmware work mode, 0–50, and its JSON data.</summary>
    public async Task StartCustomCleaningAsync(int workMode, string data, CancellationToken cancellationToken = default)
    {
        if (workMode < 0 || workMode > 50) throw new ArgumentOutOfRangeException(nameof(workMode), workMode, "Expected a firmware work mode from 0 to 50.");
        if (data is null) throw new ArgumentNullException(nameof(data));
        using var document = JsonDocument.Parse(data);
        if (document.RootElement.ValueKind != JsonValueKind.Object) throw new ArgumentException("Expected a JSON object.", nameof(data));
        await CallMiotActionAsync(4, 1, cancellationToken, new MiotActionInput(1, MiioParameters.ToNode(workMode)), new MiotActionInput(10, MiioParameters.ToNode(data))).ConfigureAwait(false);
    }

    #endregion

    #region Settings and voice packages


    /// <summary>Reads the suction, water level, resume after charging, carpet boost, child lock, volume, do-not-disturb settings and time zone in one request.</summary>
    public async Task<DeviceSettings> GetSettingsAsync(CancellationToken cancellationToken = default)
    {
        var values = await GetMiotPropertiesAsync([(2, 3), (4, 5), (4, 11), (4, 12), (4, 27),
            (7, 1), (5, 1), (5, 2), (5, 3), (8, 1)], cancellationToken: cancellationToken).ConfigureAwait(false);
        return MiioResponseReader.ConvertValue(() => new DeviceSettings((SuctionMode)Byte(values[0]),
            (WaterLevel)Byte(values[1]), Switch(values[2]), Switch(values[3]), Switch(values[4]), Byte(values[5]),
            new DndSettings(bool.Parse(values[6]), ParseTime(values[7]), ParseTime(values[8])), values[9]),
            "Unable to read X20+ settings");
    }


    /// <summary>Reads whether the do-not-disturb mode is enabled and its start and end time.</summary>
    public async Task<DndSettings> GetDndSettingsAsync(CancellationToken cancellationToken = default)
    {
        var values = await GetMiotPropertiesAsync([(5, 1), (5, 2), (5, 3)], cancellationToken: cancellationToken).ConfigureAwait(false);
        return MiioResponseReader.ConvertValue(() => new DndSettings(bool.Parse(values[0]), ParseTime(values[1]),
            ParseTime(values[2])), "Unable to read X20+ DND settings");
    }

    /// <summary>Sets the suction mode.</summary>
    public async Task SetSuctionModeAsync(SuctionMode mode, CancellationToken cancellationToken = default)
    {
        ValidateEnum(mode, nameof(mode));
        await SetMiotPropertyAsync(2, 3, (int)mode, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Sets the water level.</summary>
    public async Task SetWaterLevelAsync(WaterLevel level, CancellationToken cancellationToken = default)
    {
        ValidateEnum(level, nameof(level));
        await SetMiotPropertyAsync(4, 5, (int)level, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Enables or disables resuming the cleaning after charging.</summary>
    public Task SetResumeAfterChargingAsync(bool enabled, CancellationToken cancellationToken = default) => SetMiotPropertyAsync(4, 11, enabled ? 1 : 0, cancellationToken: cancellationToken);

    /// <summary>Enables or disables the carpet boost.</summary>
    public Task SetCarpetBoostAsync(bool enabled, CancellationToken cancellationToken = default) => SetMiotPropertyAsync(4, 12, enabled ? 1 : 0, cancellationToken: cancellationToken);

    /// <summary>Enables or disables the child lock.</summary>
    public Task SetChildLockAsync(bool enabled, CancellationToken cancellationToken = default) => SetMiotPropertyAsync(4, 27, enabled ? 1 : 0, cancellationToken: cancellationToken);

    /// <summary>Sets the mop wash reminder, 0–120 minutes.</summary>
    public async Task SetMopWashReminderAsync(int minutes, CancellationToken cancellationToken = default)
    {
        if (minutes < 0 || minutes > 120) throw new ArgumentOutOfRangeException(nameof(minutes), minutes, "Expected 0 to 120 minutes.");
        await SetMiotPropertyAsync(4, 16, minutes, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Sets the volume, 0–100 percent.</summary>
    public async Task SetVolumeAsync(int volume, CancellationToken cancellationToken = default)
    {
        if (volume < 0 || volume > 100) throw new ArgumentOutOfRangeException(nameof(volume), volume, "Expected 0 to 100 percent.");
        await SetMiotPropertyAsync(7, 1, volume, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Enables or disables the do-not-disturb mode.</summary>
    public Task SetDndEnabledAsync(bool enabled, CancellationToken cancellationToken = default) => SetMiotPropertyAsync(5, 1, enabled, cancellationToken: cancellationToken);

    /// <summary>Sets the start time of the do-not-disturb mode.</summary>
    public async Task SetDndStartTimeAsync(TimeSpan time, CancellationToken cancellationToken = default) =>
        await SetMiotPropertyAsync(5, 2, value: FormatTime(time), cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <summary>Sets the end time of the do-not-disturb mode.</summary>
    public async Task SetDndEndTimeAsync(TimeSpan time, CancellationToken cancellationToken = default) =>
        await SetMiotPropertyAsync(5, 3, value: FormatTime(time), cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <summary>Reads the extended switches of the vacuum as key/value pairs.</summary>
    public async Task<IReadOnlyDictionary<string, JsonElement>> GetExtendedSwitchesAsync(CancellationToken cancellationToken = default)
    {
        var value = await GetMiotPropertyAsync(4, 50, cancellationToken: cancellationToken).ConfigureAwait(false);
        const string operation = "Unable to read X20+ extended switches (4/50)";
        try
        {
            using var document = ParseFirmwareJson(value);
            if (document.RootElement.ValueKind != JsonValueKind.Array) throw new FormatException("Expected a k/v array.");
            var switches = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var item in document.RootElement.EnumerateArray())
            {
                var key = item.GetProperty("k").GetString();
                if (string.IsNullOrWhiteSpace(key) || switches.ContainsKey(key!)) throw new FormatException("Empty or duplicate switch key.");
                switches.Add(key!, item.GetProperty("v").Clone());
            }
            return new ReadOnlyDictionary<string, JsonElement>(switches);
        }
        catch (Exception error) when (error is JsonException or FormatException or InvalidOperationException or KeyNotFoundException)
        {
            throw new InvalidOperationException(operation, error);
        }
    }

    /// <summary>Sets one extended switch by its key.</summary>
    public async Task SetExtendedSwitchAsync(string key, int value, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("A switch key is required.", nameof(key));
        // Dreame writes one k/v object, while reads return an array of all switches.
        var data = JsonSerializer.Serialize(new SettingPayload(key, MiioParameters.ToNode(value)), MiHomeJsonContext.Default.SettingPayload);
        await SetMiotPropertyAsync(4, 50, value: data, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads the voice packet id, its installation state and progress.</summary>
    public async Task<VoiceSettings> GetVoiceSettingsAsync(CancellationToken cancellationToken = default)
    {
        var values = await GetMiotPropertiesAsync([(7, 2), (7, 3)], cancellationToken: cancellationToken).ConfigureAwait(false);
        try
        {
            using var document = ParseFirmwareJson(values[1]);
            var root = document.RootElement;
            return new VoiceSettings(values[0], root.GetProperty("state").GetString(), root.GetProperty("progress").GetInt32());
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            throw new InvalidOperationException("Unable to read X20+ voice state (7/3)", error);
        }
    }

    /// <summary>Selects the voice packet by its id.</summary>
    public async Task SetVoicePacketAsync(string packetId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(packetId)) throw new ArgumentException("A voice packet ID is required.", nameof(packetId));
        await SetMiotPropertyAsync(7, 2, value: packetId, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Asks the vacuum to install a voice package from an HTTP(S) address with its MD5 checksum and size in bytes; the command is sent once.</summary>
    public async Task InstallVoicePackageAsync(string packetId, string url, string md5, int sizeBytes, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(packetId)) throw new ArgumentException("A voice packet ID is required.", nameof(packetId));
        if (!Uri.TryCreate(url, UriKind.Absolute, out var address) || (address.Scheme != "http" && address.Scheme != "https"))
            throw new ArgumentException("An absolute HTTP(S) package URL is required.", nameof(url));
        if (md5 is null || md5.Length != 32 || !md5.All(Uri.IsHexDigit))
            throw new ArgumentException("Expected a 32-character MD5 checksum.", nameof(md5));
        if (sizeBytes <= 0) throw new ArgumentOutOfRangeException(nameof(sizeBytes), sizeBytes, "Expected a positive package size in bytes.");
        var data = JsonSerializer.Serialize(new UploadPayload(packetId, url, md5, sizeBytes), MiHomeJsonContext.Default.UploadPayload);
        await SetMiotPropertyOnceAsync(7, 4, data, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    #endregion

    #region Schedules

    /// <summary>Reads the cleaning schedule data and the time zone.</summary>
    public async Task<CleaningSchedule> GetCleaningScheduleAsync(CancellationToken cancellationToken = default)
    {
        var values = await GetMiotPropertiesAsync([(8, 2), (8, 1)], cancellationToken: cancellationToken).ConfigureAwait(false);
        return new CleaningSchedule(values[0], values[1]);
    }

    /// <summary>Sets the cleaning schedule data.</summary>
    public async Task SetCleaningScheduleAsync(string data, CancellationToken cancellationToken = default)
    {
        if (data is null) throw new ArgumentNullException(nameof(data));
        await SetMiotPropertyAsync(8, 2, value: data, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Deletes a cleaning schedule entry by its timer id.</summary>
    public async Task DeleteCleaningScheduleAsync(string timerId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(timerId)) throw new ArgumentException("A timer ID is required.", nameof(timerId));
        await CallMiotActionAsync(8, 1, cancellationToken, new MiotActionInput(3, MiioParameters.ToNode(timerId))).ConfigureAwait(false);
    }

    #endregion

    #region Formatting and parsing

    private static byte Byte(string value) => byte.Parse(value, CultureInfo.InvariantCulture);
    private static ushort UShort(string value) => ushort.Parse(value, CultureInfo.InvariantCulture);
    private static uint UInt(string value) => uint.Parse(value, CultureInfo.InvariantCulture);

    private static bool Switch(string value) => value switch
    {
        "0" => false,
        "1" => true,
        _ => throw new FormatException("Expected a 0/1 switch value.")
    };

    private static TimeSpan ParseTime(string value) =>
        TimeSpan.ParseExact(value, @"hh\:mm", CultureInfo.InvariantCulture);

    private static string FormatTime(TimeSpan time)
    {
        if (time < TimeSpan.Zero || time >= TimeSpan.FromDays(1) || time.Ticks % TimeSpan.TicksPerMinute != 0)
            throw new ArgumentOutOfRangeException(nameof(time), time, "Expected a time of day with minute precision.");
        return time.ToString(@"hh\:mm", CultureInfo.InvariantCulture);
    }

    private static JsonDocument ParseFirmwareJson(string value)
    {
        JsonDocument document;
        try { document = JsonDocument.Parse(value); }
        catch (JsonException)
        {
            // Firmware 4.5.6_1087 also returns JSON with escaped quotes but no outer quotes.
            return JsonDocument.Parse(JsonSerializer.Deserialize("\"" + value + "\"", MiHomeJsonContext.Default.String)!);
        }
        if (document.RootElement.ValueKind != JsonValueKind.String) return document;
        using (document) return JsonDocument.Parse(document.RootElement.GetString()!);
    }

    #endregion
}
