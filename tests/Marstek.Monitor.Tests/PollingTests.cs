using Marstek.Monitor.Core.Model;
using Marstek.Monitor.Core.Polling;
using Marstek.Monitor.Core.Protocol;

namespace Marstek.Monitor.Tests;

public class PollingTests
{
    private sealed class ScriptedClient(Func<int, Task<StationSnapshot>> read) : IStationClient
    {
        public int Calls;
        public int Concurrent;
        public int MaxConcurrent;
        public async Task<StationSnapshot> ReadStatusAsync(CancellationToken ct)
        {
            var n = Interlocked.Increment(ref Calls);
            var c = Interlocked.Increment(ref Concurrent);
            MaxConcurrent = Math.Max(MaxConcurrent, c);
            try { return await read(n); }
            finally { Interlocked.Decrement(ref Concurrent); }
        }
        public Task<WifiInfo> ReadWifiAsync(CancellationToken ct) => Task.FromResult(new WifiInfo("home", -65, "192.168.1.50"));
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private static StationSnapshot Snap(double soc = 74) => new(DateTimeOffset.UtcNow, soc, 3793, 5120, 144, 0, 0, 31, true, true, new EnergyCounters(0, 0, 0, 0));

    [Fact] // T9
    public async Task Three_failed_cycles_make_offline_then_recovers()
    {
        var client = new ScriptedClient(n => n is >= 2 and <= 4
            ? throw new StationTimeoutException(ReadMethod.EsGetStatus, 3)
            : Task.FromResult(Snap()));
        var svc = new PollingService(client, new PollingOptions { Interval = TimeSpan.FromMilliseconds(10) });
        var states = new List<ConnectionState>();
        svc.Updated += u => states.Add(u.State);

        for (var i = 0; i < 6; i++) await svc.RunCycleAsync(CancellationToken.None);

        Assert.Equal(new[] { ConnectionState.Online, ConnectionState.Degraded, ConnectionState.Degraded, ConnectionState.Offline, ConnectionState.Online, ConnectionState.Online }, states);
    }

    [Fact]
    public async Task Failed_cycle_keeps_last_snapshot_marked_stale()
    {
        var client = new ScriptedClient(n => n == 1 ? Task.FromResult(Snap(61)) : throw new StationTimeoutException(ReadMethod.EsGetStatus, 3));
        var svc = new PollingService(client);
        MonitorUpdate? last = null;
        svc.Updated += u => last = u;
        await svc.RunCycleAsync(CancellationToken.None);
        await svc.RunCycleAsync(CancellationToken.None);
        Assert.NotNull(last);
        Assert.True(last!.IsStale);
        Assert.Equal(61, last.Latest!.SocPercent);
        Assert.NotNull(last.LastSuccessUtc);
    }

    [Fact]
    public async Task Port_in_use_is_config_error()
    {
        var client = new ScriptedClient(_ => throw new LocalPortInUseException(30000, new Exception("x")));
        var svc = new PollingService(client);
        MonitorUpdate? last = null;
        svc.Updated += u => last = u;
        await svc.RunCycleAsync(CancellationToken.None);
        Assert.Equal(ConnectionState.ConfigError, last!.State);
        Assert.Equal("LocalPortInUse", last.ErrorKind);
    }

    [Fact] // T10
    public async Task Cycles_never_overlap_and_cancel_stops_quickly()
    {
        var client = new ScriptedClient(async _ => { await Task.Delay(60); return Snap(); });
        var svc = new PollingService(client, new PollingOptions { Interval = TimeSpan.FromMilliseconds(10) });
        using var cts = new CancellationTokenSource();
        var run = svc.RunAsync(cts.Token);
        await Task.Delay(400);
        cts.Cancel();
        var finished = await Task.WhenAny(run, Task.Delay(2000));
        Assert.Same(run, finished);
        Assert.Equal(1, client.MaxConcurrent);
        Assert.True(client.Calls >= 3);
    }

    [Fact]
    public async Task Wifi_is_read_on_first_cycle()
    {
        var client = new ScriptedClient(_ => Task.FromResult(Snap()));
        var svc = new PollingService(client);
        MonitorUpdate? last = null;
        svc.Updated += u => last = u;
        await svc.RunCycleAsync(CancellationToken.None);
        Assert.Equal(-65, last!.Wifi!.RssiDbm);
    }

    private sealed class BlockedClient : Marstek.Monitor.Core.Protocol.IStationClient
    {
        public Task<Marstek.Monitor.Core.Model.StationSnapshot> ReadStatusAsync(CancellationToken ct)
            => throw new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.HostUnreachable);
        public Task<Marstek.Monitor.Core.Model.WifiInfo> ReadWifiAsync(CancellationToken ct) => throw new NotSupportedException();
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Refused_send_reports_offline_at_once_instead_of_hanging()
    {
        var polling = new Marstek.Monitor.Core.Polling.PollingService(new BlockedClient());
        Marstek.Monitor.Core.Model.MonitorUpdate? last = null;
        polling.Updated += u => last = u;
        await polling.RunCycleAsync(CancellationToken.None);
        Assert.Equal(Marstek.Monitor.Core.Model.ConnectionState.Offline, last!.State);
        Assert.StartsWith("NetworkBlocked", last.ErrorKind);
    }
}
