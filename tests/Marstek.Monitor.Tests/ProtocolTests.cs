using System.Net;
using Marstek.Monitor.Core.Model;
using Marstek.Monitor.Core.Protocol;
using Marstek.Monitor.Tests.Support;

namespace Marstek.Monitor.Tests;

public class ProtocolTests
{
    private static UdpStationClient Client(FakeStation s, int attempts = 3, double timeoutSeconds = 0.3)
        => new(new StationEndpoint(IPAddress.Loopback, s.Port),
               new UdpClientOptions { Attempts = attempts, AttemptTimeout = TimeSpan.FromSeconds(timeoutSeconds), LocalPort = 0 });

    [Fact] // T1
    public async Task ReadStatus_maps_real_fixture_to_snapshot()
    {
        using var station = new FakeStation();
        await using var client = Client(station);
        var s = await client.ReadStatusAsync(CancellationToken.None);
        Assert.Equal(74, s.SocPercent);
        Assert.Equal(3793, s.RemainingWh);
        Assert.Equal(5120, s.RatedWh);
        Assert.Equal(144, s.LoadW);
        Assert.Equal(0, s.GridW);
        Assert.Equal(31.0, s.BatteryTempC);
        Assert.True(s.ChargeAllowed);
        Assert.Equal(94867, s.Counters.GridInWh);
    }

    [Theory]
    [InlineData("65526", -10)]
    [InlineData("144", 144)]
    [InlineData("0", 0)]
    [InlineData("-10", -10)]
    [InlineData("32767", 32767)]
    public void Power_fields_sent_as_unsigned_16_bit_are_read_back_as_signed(string raw, double expected)
    {
        using var doc = System.Text.Json.JsonDocument.Parse($"{{\"offgrid_power\":{raw}}}");
        Assert.Equal(expected, SnapshotParser.Power(doc.RootElement, "offgrid_power"));
    }

    [Fact] // T2
    public async Task Retries_when_first_two_attempts_are_dropped()
    {
        using var station = new FakeStation { DropFirstAttempts = 2 };
        await using var client = Client(station);
        var s = await client.ReadStatusAsync(CancellationToken.None);
        Assert.Equal(74, s.SocPercent);
        Assert.True(station.RequestCount >= 3);
    }

    [Fact] // T3
    public async Task Gives_timeout_after_all_attempts()
    {
        using var station = new FakeStation { Silent = true };
        await using var client = Client(station, attempts: 2, timeoutSeconds: 0.15);
        await Assert.ThrowsAsync<StationTimeoutException>(() => client.ReadStatusAsync(CancellationToken.None));
        Assert.Equal(2, station.RequestCount);
    }

    [Fact] // T4
    public void Request_builder_only_knows_read_methods()
    {
        foreach (var m in Enum.GetValues<ReadMethod>())
        {
            var name = RequestBuilder.MethodName(m);
            Assert.DoesNotContain("Set", name);
            Assert.DoesNotContain("Ctrl", name);
            Assert.DoesNotContain("Adv", name);
            Assert.EndsWith(m == ReadMethod.GetDevice ? "GetDevice" : "GetStatus", name);
        }
    }

    [Fact] // T4
    public void Source_has_no_write_method_names()
    {
        var root = FindRepoRoot();
        var banned = new[] { "SetMode", "DOD.SET", "Led.Ctrl", "Ble.Adv" };
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")))
        {
            var text = File.ReadAllText(file);
            foreach (var b in banned) Assert.False(text.Contains(b), $"{file} contains {b}");
        }
    }

    [Fact] // T5
    public void Foreign_source_address_is_rejected()
    {
        Assert.True(UdpStationClient.IsFromStation(new IPEndPoint(IPAddress.Parse("192.168.1.50"), 30000), IPAddress.Parse("192.168.1.50")));
        Assert.False(UdpStationClient.IsFromStation(new IPEndPoint(IPAddress.Parse("192.168.0.99"), 30000), IPAddress.Parse("192.168.1.50")));
    }

    [Fact] // T6
    public async Task Reply_with_wrong_id_is_ignored_and_right_one_accepted()
    {
        using var station = new FakeStation
        {
            Behaviour = (method, id, _) => new[]
            {
                Fixtures.Reply(id + 100, "ES.GetStatus").Replace("74","1"),
                Fixtures.Reply(id, method),
            },
        };
        await using var client = Client(station);
        var s = await client.ReadStatusAsync(CancellationToken.None);
        Assert.Equal(74, s.SocPercent);
    }

    [Theory] // T7
    [InlineData("not json at all")]
    [InlineData("{\"id\":")]
    [InlineData("[1,2,3]")]
    public async Task Malformed_datagrams_are_ignored(string junk)
    {
        using var station = new FakeStation
        {
            Behaviour = (method, id, _) => new[] { junk, Fixtures.Reply(id, method) },
        };
        await using var client = Client(station);
        var s = await client.ReadStatusAsync(CancellationToken.None);
        Assert.Equal(74, s.SocPercent);
    }

    [Fact] // T8
    public async Task Station_error_becomes_typed_exception()
    {
        using var station = new FakeStation
        {
            Behaviour = (_, id, _) => new[] { Fixtures.Error(id, -32601) },
        };
        await using var client = Client(station);
        var ex = await Assert.ThrowsAsync<StationErrorException>(() => client.ReadStatusAsync(CancellationToken.None));
        Assert.Equal(-32601, ex.Code);
    }

    [Fact]
    public async Task Bat_failure_keeps_es_values()
    {
        using var station = new FakeStation
        {
            Behaviour = (method, id, _) => method == "Bat.GetStatus"
                ? new[] { Fixtures.Error(id, -32603) }
                : new[] { Fixtures.Reply(id, method) },
        };
        await using var client = Client(station);
        var s = await client.ReadStatusAsync(CancellationToken.None);
        Assert.Equal(74, s.SocPercent);
        Assert.Null(s.BatteryTempC);
    }

    [Fact] // T11
    public async Task Discovery_finds_station_through_target_endpoint()
    {
        using var station = new FakeStation { DropFirstAttempts = 1 };
        var found = await StationDiscovery.DiscoverAsync(station.Port, TimeSpan.FromSeconds(1.5), station.EndPoint, localPort: 0);
        var info = Assert.Single(found);
        Assert.Equal("VenusE 3.0", info.Device);
        Assert.Equal(151, info.Firmware);
        Assert.Equal("192.168.1.50", info.Address);
    }

    [Fact] // T11
    public async Task Discovery_returns_empty_when_nothing_answers()
    {
        using var station = new FakeStation { Silent = true };
        var found = await StationDiscovery.DiscoverAsync(station.Port, TimeSpan.FromSeconds(0.6), station.EndPoint, localPort: 0);
        Assert.Empty(found);
    }

    [Fact] // T12
    public void Parser_is_tolerant_of_missing_and_unknown_fields()
    {
        using var es = System.Text.Json.JsonDocument.Parse("""{"bat_soc":"55","mystery":{"a":1}}""");
        var s = SnapshotParser.Parse(es.RootElement, null, DateTimeOffset.UnixEpoch);
        Assert.Equal(55, s.SocPercent);
        Assert.Null(s.LoadW);
        Assert.Null(s.BatteryTempC);
        Assert.Null(s.RatedWh);
    }

    [Fact]
    public async Task Port_in_use_is_reported()
    {
        using var occupied = new System.Net.Sockets.UdpClient(new IPEndPoint(IPAddress.Any, 0));
        var port = ((IPEndPoint)occupied.Client.LocalEndPoint!).Port;
        await using var client = new UdpStationClient(new StationEndpoint(IPAddress.Loopback, 9),
            new UdpClientOptions { LocalPort = port, Attempts = 1, AttemptTimeout = TimeSpan.FromMilliseconds(100) });
        await Assert.ThrowsAsync<LocalPortInUseException>(() => client.ReadWifiAsync(CancellationToken.None));
    }

    internal static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MarstekMonitor.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("solution root not found");
    }
}
