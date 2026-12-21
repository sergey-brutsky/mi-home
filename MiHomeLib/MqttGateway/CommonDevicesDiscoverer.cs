using MiHomeLib.MqttGateway.Discovery;
using System;
using Microsoft.Extensions.Logging;
using MiHomeLib.Helpers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace MiHomeLib.MqttGateway;

internal sealed class CommonDevicesDiscoverer(
    string host,
    int port,
    string login,
    string endMarker,
    string zigbeePath,
    string blePath,
    TimeSpan? silenceTimeout = null,
    ILogger? logger = null) : IDevicesDiscoverer
{
    private readonly GatewayFileReader _files = new(host, port, login, endMarker, silenceTimeout ?? TimeSpan.FromSeconds(10));
    // BLE and mesh devices live in the same database. The copy downloaded for BLE discovery is kept
    // only for the mesh discovery that follows it, so a later discovery run still sees a fresh database
    private byte[]? _bleDbForMesh;

    private int _walWarningLogged;

    public async Task<List<BleDeviceInfo>> DiscoverBleDevicesAsync(CancellationToken cancellationToken)
    {
        _bleDbForMesh = null;
        var rows = await ReadTableAsync("gateway_authed_table", "pid", null, cancellationToken).ConfigureAwait(false);
        return ReadRows(rows, "gateway_authed_table", "pid", (did, pid, mac) => new BleDeviceInfo(did, pid, mac));
    }

    public async Task<List<MeshDeviceInfo>> DiscoverMeshDevicesAsync(CancellationToken cancellationToken)
    {
        var cached = _bleDbForMesh;
        _bleDbForMesh = null;
        var rows = await ReadTableAsync("mesh_device_v3", "pdid", cached, cancellationToken).ConfigureAwait(false);
        return ReadRows(rows, "mesh_device_v3", "pdid", (did, pdid, mac) => new MeshDeviceInfo(did, pdid, mac));
    }

    private async Task<List<object?[]>> ReadTableAsync(string table, string idColumn, byte[]? database,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            database ??= await _files.ReadFileAsync(blePath, cancellationToken).ConfigureAwait(false);
            if (SqliteTableReader.IsWalDatabase(database) && Interlocked.Exchange(ref _walWarningLogged, 1) == 0)
                logger?.LogWarning("The gateway database '{Path}' uses WAL mode; recently paired or removed devices may not be reflected until the gateway checkpoints it.", blePath);

            try
            {
                var found = SqliteTableReader.TryReadTable(database, table, ["did", idColumn, "mac"], out var rows);
                if (table == "gateway_authed_table")
                {
                    if (!found) throw new InvalidDataException("The SQLite database does not contain the 'gateway_authed_table' table.");
                    _bleDbForMesh = database;
                }
                // A missing mesh table on older firmware yields an empty list.
                return rows;
            }
            catch (InvalidDataException) when (attempt == 0)
            {
                // A concurrent write may have torn the downloaded snapshot.
                database = null;
            }
        }
    }

    private List<T> ReadRows<T>(List<object?[]> rows, string table, string idColumn, Func<string, int, string, T> create)
    {
        var devices = new List<T>(rows.Count);
        foreach (var row in rows)
        {
            if (row[0] is not string did || string.IsNullOrWhiteSpace(did)) Skip("did");
            else if (row[1] is not long id || id is < int.MinValue or > int.MaxValue) Skip(idColumn);
            else if (row[2] is not string mac || string.IsNullOrWhiteSpace(mac)) Skip("mac");
            else devices.Add(create(did, (int)id, mac));
        }
        return devices;

        void Skip(string column)
        {
            logger?.LogWarning("Skipping a {Table} row with an invalid '{Column}' value; the device in this row is not discovered.", table, column);
            MiHomeMetrics.RecordMessageDropped("Mqtt", "invalid_discovery_row");
        }
    }

    public async Task<List<ZigBeeDeviceInfo>> DiscoverZigBeeDevicesAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var json = JsonNode.Parse(Encoding.ASCII.GetString(await _files.ReadFileAsync(zigbeePath, cancellationToken).ConfigureAwait(false)));

        return [.. json!["devInfo"]!
                .AsArray()
                .Select(x => new ZigBeeDeviceInfo(x!["did"]!.ToString()!, x["model"]!.ToString()!))];
    }
}
