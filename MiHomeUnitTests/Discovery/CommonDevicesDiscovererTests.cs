using MiHomeUnitTests.Infrastructure.Fakes;
using System;
using System.Linq;
using Microsoft.Extensions.Logging;
using MiHomeUnitTests.Infrastructure;
using MiHomeLib.MiioDevices;
using Moq;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System.Threading;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using MiHomeLib.MqttGateway;
using Xunit;

namespace MiHomeUnitTests.Discovery;

public class CommonDevicesDiscovererTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    public async Task Nonpositive_Silence_Timeout_Retains_The_One_Millisecond_Minimum(int milliseconds)
    {
        await using var server = new FakeTelnetServer([], silent: true);
        var reader = new GatewayFileReader("127.0.0.1", server.Port, "admin", "# ", TimeSpan.FromMilliseconds(milliseconds));
        Func<Task> read = async () => await reader.ReadFileAsync("/data/test.db", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2));
        await read.Should().ThrowAsync<TimeoutException>().WithMessage("*marker*");
    }

    [Fact]
    public async Task Closing_The_Connection_Reports_End_Of_Stream()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var reader = new GatewayFileReader("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port,
            "admin", "# ", TimeSpan.FromSeconds(1));
        var read = reader.ReadFileAsync("/data/test.db", CancellationToken.None);
        using var connection = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(2));
        connection.Close();
        Func<Task> wait = async () => await read.WaitAsync(TimeSpan.FromSeconds(2));
        await wait.Should().ThrowAsync<EndOfStreamException>();
    }

    [Fact]
    public async Task Answer_That_Is_Not_Base64_Reports_The_File_And_The_Gateway_Answer()
    {
        await using var server = new FakeTelnetServer(new() { ["/data/test.db"] = [1, 2, 3] },
            catAnswer: (_, _) => "sh: base64: not found");
        var reader = new GatewayFileReader("127.0.0.1", server.Port, "admin", "# ", TimeSpan.FromSeconds(1));

        Func<Task> read = () => reader.ReadFileAsync("/data/test.db", CancellationToken.None);

        var error = await read.Should().ThrowAsync<InvalidDataException>();
        error.Which.Message.Should().Contain("/data/test.db").And.Contain("base64: not found");
    }

    [Fact]
    public async Task Base64_Of_Invalid_Length_Reports_The_File()
    {
        await using var server = new FakeTelnetServer(new() { ["/data/test.db"] = [1, 2, 3] }, catAnswer: (_, _) => "AQI");
        var reader = new GatewayFileReader("127.0.0.1", server.Port, "admin", "# ", TimeSpan.FromSeconds(1));

        Func<Task> read = () => reader.ReadFileAsync("/data/test.db", CancellationToken.None);

        var error = await read.Should().ThrowAsync<InvalidDataException>();
        error.Which.Message.Should().Contain("/data/test.db");
        error.Which.InnerException.Should().BeOfType<FormatException>();
    }

    [Fact(Timeout = 30_000)]
    public async Task Endless_Answer_Without_A_Prompt_Is_Limited_In_Size()
    {
        await using var server = new FakeTelnetServer([], floodAfterLogin: true);
        var reader = new GatewayFileReader("127.0.0.1", server.Port, "admin", "# ", TimeSpan.FromSeconds(5))
        {
            MaxResponseChars = 10_000
        };

        var elapsed = Stopwatch.StartNew();
        Func<Task> read = () => reader.ReadFileAsync("/data/test.db", CancellationToken.None);
        await read.Should().ThrowAsync<InvalidDataException>().WithMessage("*10000 characters*");
        elapsed.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5));
    }

    [Fact(Timeout = 30_000)]
    public async Task Endless_Answer_Without_A_Prompt_Is_Limited_In_Time()
    {
        await using var server = new FakeTelnetServer([], floodAfterLogin: true);
        var reader = new GatewayFileReader("127.0.0.1", server.Port, "admin", "# ", TimeSpan.FromSeconds(5))
        {
            TotalTimeout = TimeSpan.FromMilliseconds(500)
        };

        var elapsed = Stopwatch.StartNew();
        Func<Task> read = () => reader.ReadFileAsync("/data/test.db", CancellationToken.None);
        await read.Should().ThrowAsync<TimeoutException>().WithMessage("*/data/test.db*");
        elapsed.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(3));
    }

    [Fact(Timeout = 30_000)]
    public async Task Caller_Cancellation_During_An_Endless_Answer_Is_Not_A_Timeout()
    {
        await using var server = new FakeTelnetServer([], floodAfterLogin: true);
        var reader = new GatewayFileReader("127.0.0.1", server.Port, "admin", "# ", TimeSpan.FromSeconds(5));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        Func<Task> read = () => reader.ReadFileAsync("/data/test.db", cancellation.Token);

        await read.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Missing_File_Reports_The_Error()
    {
        await using var server = new FakeTelnetServer([]);
        var reader = new GatewayFileReader("127.0.0.1", server.Port, "admin", "# ", TimeSpan.FromSeconds(1));
        Func<Task> read = () => reader.ReadFileAsync("/missing", CancellationToken.None);
        await read.Should().ThrowAsync<FileNotFoundException>().WithMessage("*/missing*");
    }

    [Fact]
    public async Task File_Read_Can_Be_Cancelled_During_Silence()
    {
        await using var server = new FakeTelnetServer([], silent: true);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        var reader = new GatewayFileReader("127.0.0.1", server.Port, "admin", "# ", TimeSpan.FromSeconds(5));
        Func<Task> read = async () => await reader.ReadFileAsync("/data/test.db", cancellation.Token).WaitAsync(TimeSpan.FromSeconds(2));
        await read.Should().ThrowAsync<OperationCanceledException>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task File_Reader_Preserves_Large_Binary_Files_And_Fragmented_End_Markers(bool splitPrompt)
    {
        var expected = new byte[256 * 1024];
        new Random(123).NextBytes(expected);
        await using var server = new FakeTelnetServer(new() { ["/data/test.db"] = expected }, splitPrompt: splitPrompt);
        var reader = new GatewayFileReader("127.0.0.1", server.Port, "admin", "# ", TimeSpan.FromSeconds(2));

        var actual = await reader.ReadFileAsync("/data/test.db", CancellationToken.None);

        actual.Should().Equal(expected);
        server.CatCount.Should().Be(1);
    }

    private const string ZIGBEE_PATH = "/data/zigbee/device.info";
    private const string BLE_PATH = "/data/miio/mible_local.db";

    /// <summary>
    /// Builds mible_local.db with the same tables the gateway has: one BLE and one mesh device
    /// </summary>
    private static byte[] BuildMibleDb(bool withMeshTable = true)
    {
        var path = Path.GetTempFileName();

        try
        {
            using (var conn = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                conn.Open();
                var cmd = conn.CreateCommand();
                cmd.CommandText =
                    "CREATE TABLE gateway_authed_table(macpid CHAR(16) PRIMARY KEY NOT NULL, mac CHAR(12) NOT NULL, pid INTEGER NOT NULL, token CHAR(24) NOT NULL, did CHAR(20) NOT NULL, beaconkey CHAR(40) NOT NULL);" +
                    "INSERT INTO gateway_authed_table VALUES('k', '79e0fe38c1a4', 1371, 't', 'blt.3.ble', 'b');" +
                    (withMeshTable
                        ? "CREATE TABLE mesh_device_v3(did CHAR(20) PRIMARY KEY, mac CHAR(12), pdid INTEGER, uni_addr INTEGER);" +
                          "INSERT INTO mesh_device_v3 VALUES('1063744008', 'aa:bb:cc:dd:ee:ff', 1945, 13);"
                        : "");
                cmd.ExecuteNonQuery();
            }

            return File.ReadAllBytes(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static byte[] BuildMibleDbWithManyBleDevices(int deviceCount)
    {
        var path = Path.GetTempFileName();

        try
        {
            using (var conn = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                conn.Open();
                using (var create = conn.CreateCommand())
                {
                    create.CommandText =
                        "CREATE TABLE gateway_authed_table(macpid CHAR(16) PRIMARY KEY NOT NULL, mac CHAR(12) NOT NULL, pid INTEGER NOT NULL, token CHAR(24) NOT NULL, did CHAR(20) NOT NULL, beaconkey CHAR(40) NOT NULL);";
                    create.ExecuteNonQuery();
                }

                for (var i = 0; i < deviceCount; i++)
                {
                    using var insert = conn.CreateCommand();
                    insert.CommandText = "INSERT INTO gateway_authed_table VALUES($macpid, $mac, 1371, $token, $did, 'b');";
                    insert.Parameters.AddWithValue("$macpid", $"key-{i:D4}");
                    insert.Parameters.AddWithValue("$mac", "79e0fe38c1a4");
                    insert.Parameters.AddWithValue("$token", i == 0 ? new string('x', 10_000) : "t");
                    insert.Parameters.AddWithValue("$did", $"blt.3.device{i:D4}");
                    insert.ExecuteNonQuery();
                }
            }

            return File.ReadAllBytes(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Split_Prompt_Is_Recognized()
    {
        await using var server = new FakeTelnetServer(new() { [ZIGBEE_PATH] = Encoding.ASCII.GetBytes("{\"devInfo\":[]}") }, splitPrompt: true);
        var discoverer = new CommonDevicesDiscoverer("127.0.0.1", server.Port, "admin", "# ", ZIGBEE_PATH, "", TimeSpan.FromMilliseconds(500));
        var devices = await discoverer.DiscoverZigBeeDevicesAsync(CancellationToken.None);
        devices.Should().BeEmpty();
    }

    [Fact]
    public async Task Password_Request_Gives_Authentication_Error()
    {
        await using var server = new FakeTelnetServer([], password: true);
        var discoverer = new CommonDevicesDiscoverer("127.0.0.1", server.Port, "admin", "# ", ZIGBEE_PATH, "", TimeSpan.FromMilliseconds(500));
        Func<Task> discover = () => discoverer.DiscoverZigBeeDevicesAsync(CancellationToken.None);
        await discover.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task Ble_And_Mesh_Discovery_Download_Database_Once()
    {
        // Arrange
        await using var server = new FakeTelnetServer(new() { [BLE_PATH] = BuildMibleDb() });
        var discoverer = new CommonDevicesDiscoverer("127.0.0.1", server.Port, "admin", "# ", ZIGBEE_PATH, BLE_PATH);

        // Act
        var ble = await discoverer.DiscoverBleDevicesAsync(CancellationToken.None);
        var mesh = await discoverer.DiscoverMeshDevicesAsync(CancellationToken.None);

        // Assert
        ble.Should().ContainSingle();
        ble[0].Did.Should().Be("blt.3.ble");
        ble[0].Pdid.Should().Be(1371);
        ble[0].Mac.Should().Be("79e0fe38c1a4");

        mesh.Should().ContainSingle();
        mesh[0].Did.Should().Be("1063744008");
        mesh[0].Pdid.Should().Be(1945);
        mesh[0].Mac.Should().Be("aa:bb:cc:dd:ee:ff");

        server.CatCount.Should().Be(1, "BLE and mesh devices live in the same mible_local.db");
    }

    [Fact]
    public async Task Mesh_Discovery_Without_Mesh_Table_Returns_Empty_List()
    {
        // Arrange: older firmware has no mesh_device_v3
        await using var server = new FakeTelnetServer(new() { [BLE_PATH] = BuildMibleDb(withMeshTable: false) });
        var discoverer = new CommonDevicesDiscoverer("127.0.0.1", server.Port, "admin", "# ", ZIGBEE_PATH, BLE_PATH);

        // Act & Assert
        (await discoverer.DiscoverMeshDevicesAsync(CancellationToken.None)).Should().BeEmpty();
        (await discoverer.DiscoverBleDevicesAsync(CancellationToken.None)).Should().ContainSingle();
    }

    [Fact]
    public async Task Ble_Discovery_Reads_Multiple_Btree_Pages_And_Overflow_Payloads()
    {
        await using var server = new FakeTelnetServer(new() { [BLE_PATH] = BuildMibleDbWithManyBleDevices(300) });
        var discoverer = new CommonDevicesDiscoverer("127.0.0.1", server.Port, "admin", "# ", ZIGBEE_PATH, BLE_PATH);

        var devices = await discoverer.DiscoverBleDevicesAsync(CancellationToken.None);

        devices.Should().HaveCount(300);
        devices[0].Did.Should().Be("blt.3.device0000");
        devices[^1].Did.Should().Be("blt.3.device0299");
    }

    [Fact]
    public async Task Silent_Gateway_Fails_With_Timeout_Instead_Of_Hanging()
    {
        // Arrange: gateway accepts the connection but never prints a prompt
        await using var server = new FakeTelnetServer([], silent: true);
        var timeout = TimeSpan.FromMilliseconds(250);
        var discoverer = new CommonDevicesDiscoverer(
            "127.0.0.1", server.Port, "admin", "# ", ZIGBEE_PATH, "", timeout);
        var stopwatch = Stopwatch.StartNew();

        // Act
        var discovery = discoverer.DiscoverZigBeeDevicesAsync(CancellationToken.None);
        var finished = await Task.WhenAny(discovery, Task.Delay(TimeSpan.FromSeconds(3))) == discovery;

        // Assert: fails after the shortened test-only timeout
        finished.Should().BeTrue("discovery must not wait for the gateway forever");
        await discovery.Invoking(x => x).Should().ThrowAsync<Exception>().WithMessage("*marker*");
        stopwatch.Elapsed.Should().BeGreaterThan(timeout - TimeSpan.FromMilliseconds(20))
            .And.BeLessThan(TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task ZigBee_Devices_Are_Read_From_Device_Info()
    {
        // Arrange
        var deviceInfo = "{\"devInfo\":[{\"did\":\"lumi.158d000aaa\",\"model\":\"lumi.sensor_ht\"}]}";
        await using var server = new FakeTelnetServer(new() { [ZIGBEE_PATH] = Encoding.ASCII.GetBytes(deviceInfo) });
        var discoverer = new CommonDevicesDiscoverer("127.0.0.1", server.Port, "admin", "# ", ZIGBEE_PATH, "");

        // Act
        var devices = await discoverer.DiscoverZigBeeDevicesAsync(CancellationToken.None);

        // Assert
        devices.Should().ContainSingle();
        devices[0].Did.Should().Be("lumi.158d000aaa");
        devices[0].Model.Should().Be("lumi.sensor_ht");
    }

    [Theory]
    [InlineData("{\"model\":\"lumi.sensor_ht\"}", "did")]
    [InlineData("{\"did\":\"lumi.158d000bbb\",\"model\":5}", "model")]
    [InlineData("\"not an object\"", "entry")]
    public async Task ZigBee_Discovery_Skips_Only_The_Invalid_Entry(string invalidEntry, string field)
    {
        var deviceInfo = "{\"devInfo\":[{\"did\":\"lumi.158d000aaa\",\"model\":\"lumi.sensor_ht\"}," + invalidEntry +
            ",{\"did\":\"lumi.158d000ccc\",\"model\":\"lumi.sensor_magnet\"}]}";
        await using var server = new FakeTelnetServer(new() { [ZIGBEE_PATH] = Encoding.ASCII.GetBytes(deviceInfo) });
        using var logs = new ErrorRecordingLoggerFactory();
        var discoverer = new CommonDevicesDiscoverer("127.0.0.1", server.Port, "admin", "# ", ZIGBEE_PATH, "",
            logger: logs.CreateLogger<CommonDevicesDiscoverer>());

        var devices = await discoverer.DiscoverZigBeeDevicesAsync(CancellationToken.None);

        Assert.Equal(new[] { "lumi.158d000aaa", "lumi.158d000ccc" }, devices.Select(device => device.Did));
        Assert.Single(logs.Entries, entry => entry.Level == LogLevel.Warning &&
            entry.Message.Contains($"invalid '{field}' value", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Empty_File_Is_Read_As_Empty_Content()
    {
        await using var server = new FakeTelnetServer(new() { ["/data/empty.db"] = [] });
        var reader = new GatewayFileReader("127.0.0.1", server.Port, "admin", "# ", TimeSpan.FromSeconds(1));

        var content = await reader.ReadFileAsync("/data/empty.db", CancellationToken.None);

        content.Should().BeEmpty();
    }

    [Fact]
    public async Task ZigBee_Device_List_Read_Empty_During_A_Write_Is_Downloaded_Again()
    {
        var deviceInfo = "{\"devInfo\":[{\"did\":\"lumi.158d000aaa\",\"model\":\"lumi.sensor_ht\"}]}";
        await using var server = new FakeTelnetServer(new() { [ZIGBEE_PATH] = Encoding.ASCII.GetBytes(deviceInfo) },
            catAnswer: (_, read) => read == 1 ? string.Empty : null);
        var discoverer = new CommonDevicesDiscoverer("127.0.0.1", server.Port, "admin", "# ", ZIGBEE_PATH, "");

        var devices = await discoverer.DiscoverZigBeeDevicesAsync(CancellationToken.None);

        devices.Should().ContainSingle().Which.Did.Should().Be("lumi.158d000aaa");
        server.CatCount.Should().Be(2);
    }

    [Fact]
    public async Task ZigBee_Device_List_Empty_Twice_Reports_The_File_Not_Base64()
    {
        await using var server = new FakeTelnetServer(new() { [ZIGBEE_PATH] = [] });
        var discoverer = new CommonDevicesDiscoverer("127.0.0.1", server.Port, "admin", "# ", ZIGBEE_PATH, "");

        Func<Task> discover = () => discoverer.DiscoverZigBeeDevicesAsync(CancellationToken.None);

        var error = await discover.Should().ThrowAsync<InvalidDataException>().WithMessage($"*{ZIGBEE_PATH}*");
        error.Which.Message.Should().NotContain("base64");
        server.CatCount.Should().Be(2);
    }

    [Fact]
    public async Task Ble_Database_Empty_Twice_Is_Downloaded_Twice()
    {
        await using var server = new FakeTelnetServer(new() { [BLE_PATH] = [] });
        var discoverer = new CommonDevicesDiscoverer("127.0.0.1", server.Port, "admin", "# ", ZIGBEE_PATH, BLE_PATH);

        Func<Task> discover = () => discoverer.DiscoverBleDevicesAsync(CancellationToken.None);

        var error = await discover.Should().ThrowAsync<InvalidDataException>();
        error.Which.Message.Should().NotContain("base64");
        server.CatCount.Should().Be(2);
    }

    [Fact]
    public async Task ZigBee_Device_List_Torn_By_A_Concurrent_Write_Is_Downloaded_Again()
    {
        var deviceInfo = "{\"devInfo\":[{\"did\":\"lumi.158d000aaa\",\"model\":\"lumi.sensor_ht\"}]}";
        await using var server = new FakeTelnetServer(new() { [ZIGBEE_PATH] = Encoding.ASCII.GetBytes(deviceInfo) },
            catAnswer: (_, read) => read == 1 ? Convert.ToBase64String(Encoding.ASCII.GetBytes("{\"devInfo\":[{\"did\":")) : null);
        var discoverer = new CommonDevicesDiscoverer("127.0.0.1", server.Port, "admin", "# ", ZIGBEE_PATH, "");

        var devices = await discoverer.DiscoverZigBeeDevicesAsync(CancellationToken.None);

        devices.Should().ContainSingle().Which.Did.Should().Be("lumi.158d000aaa");
        server.CatCount.Should().Be(2);
    }

    [Theory]
    [InlineData("{\"devInfo\":[{\"did\":")]
    [InlineData("{\"devices\":[]}")]
    public async Task ZigBee_Device_List_Invalid_Twice_Reports_The_File(string invalidList)
    {
        await using var server = new FakeTelnetServer(new() { [ZIGBEE_PATH] = Encoding.ASCII.GetBytes(invalidList) });
        var discoverer = new CommonDevicesDiscoverer("127.0.0.1", server.Port, "admin", "# ", ZIGBEE_PATH, "");

        Func<Task> discover = () => discoverer.DiscoverZigBeeDevicesAsync(CancellationToken.None);

        await discover.Should().ThrowAsync<InvalidDataException>().WithMessage($"*{ZIGBEE_PATH}*");
        server.CatCount.Should().Be(2);
    }

    [Theory]
    [InlineData(false, null)]
    [InlineData(false, "1234567890")]
    [InlineData(true, null)]
    public async Task Discovery_Skips_Only_The_Invalid_Row(bool mesh, string mac)
    {
        var path = Path.GetTempFileName();
        byte[] db;
        try
        {
            using (var connection = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "CREATE TABLE gateway_authed_table(mac TEXT, pid INTEGER, did TEXT);" +
                    "CREATE TABLE mesh_device_v3(mac TEXT, pdid INTEGER, did TEXT);" +
                    (mesh
                        ? "INSERT INTO mesh_device_v3 VALUES ('aa:bb:cc:dd:ee:01',1945,'1'), ('aa:bb:cc:dd:ee:02',NULL,'2'), ('aa:bb:cc:dd:ee:03',1945,'3');"
                        : "INSERT INTO gateway_authed_table VALUES ('79e0fe38c1a4',1371,'1'), ($mac,1371,'2'), ('79e0fe38c1a6',1371,'3');");
                if (!mesh) command.Parameters.AddWithValue("$mac", (object)mac ?? DBNull.Value);
                command.ExecuteNonQuery();
            }
            db = File.ReadAllBytes(path);
        }
        finally { File.Delete(path); }

        await using var server = new FakeTelnetServer(new()
        {
            [BLE_PATH] = db, [ZIGBEE_PATH] = Encoding.ASCII.GetBytes("{\"devInfo\":[]}")
        });
        using var logs = new ErrorRecordingLoggerFactory();
        var discoverer = new CommonDevicesDiscoverer("127.0.0.1", server.Port, "admin", "# ", ZIGBEE_PATH, BLE_PATH,
            logger: logs.CreateLogger<CommonDevicesDiscoverer>());
        await using var gateway = new MultimodeGateway("gateway", Mock.Of<IMiioTransport>(), Mock.Of<IMqttTransport>(), discoverer, logs);
        await gateway.DiscoverDevicesAsync();

        Assert.Equal(new[] { "1", "3" }, gateway.GetDevices().Select(d => d.DeviceId).OrderBy(id => id));
        // This fixture also has no Zigbee devices, which generates its own warning.
        Assert.Single(logs.Entries, x => x.Level == LogLevel.Warning && x.Message.StartsWith("Skipping ", StringComparison.Ordinal));
    }


    [Fact]
    public async Task SQLite412_Wal_Warning_Is_Logged_Once_Per_Discoverer()
    {
        await using var server = new FakeTelnetServer(new() { [BLE_PATH] = Helpers.SqliteTableReaderTests.CheckpointedDatabase() });
        using var logs = new ErrorRecordingLoggerFactory();
        var discoverer = new CommonDevicesDiscoverer("127.0.0.1", server.Port, "admin", "# ", ZIGBEE_PATH, BLE_PATH,
            logger: logs.CreateLogger<CommonDevicesDiscoverer>());
        for (var i = 0; i < 2; i++)
        {
            Assert.Single(await discoverer.DiscoverBleDevicesAsync(CancellationToken.None));
            Assert.Empty(await discoverer.DiscoverMeshDevicesAsync(CancellationToken.None));
        }
        Assert.Single(logs.Entries, x => x.Level == LogLevel.Warning && x.Message.Contains("WAL") && x.Message.Contains(BLE_PATH));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SQLite412_Invalid_Database_Is_Downloaded_Exactly_Twice(bool ble)
    {
        await using var server = new FakeTelnetServer(new() { [BLE_PATH] = [1, 2, 3] });
        var discoverer = new CommonDevicesDiscoverer("127.0.0.1", server.Port, "admin", "# ", ZIGBEE_PATH, BLE_PATH);
        if (ble) await Assert.ThrowsAsync<InvalidDataException>(() => discoverer.DiscoverBleDevicesAsync(CancellationToken.None));
        else await Assert.ThrowsAsync<InvalidDataException>(() => discoverer.DiscoverMeshDevicesAsync(CancellationToken.None));
        Assert.Equal(2, server.CatCount);
    }

}
