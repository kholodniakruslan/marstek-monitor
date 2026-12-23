using Marstek.Monitor.Core.Model;
using Marstek.Monitor.Core.Protocol;

namespace Marstek.Monitor.Core.Polling;

public sealed class PollingOptions
{
    public TimeSpan Interval { get; init; } = TimeSpan.FromSeconds(10);
    public int FailedCyclesForOffline { get; init; } = 3;
    public int WifiEveryCycles { get; init; } = 6;
}

/// <summary>
/// Polls the station in a loop. Cycles never overlap: a slow cycle delays the next one, skipped ticks are not queued.
/// </summary>
public sealed class PollingService
{
    private readonly IStationClient _client;
    private readonly PollingOptions _options;
    private int _failedCycles;
    private int _cycle;
    private StationSnapshot? _latest;
    private DateTimeOffset? _lastSuccess;
    private WifiInfo? _wifi;

    public event Action<MonitorUpdate>? Updated;

    public PollingService(IStationClient client, PollingOptions? options = null)
    {
        _client = client;
        _options = options ?? new PollingOptions();
    }

    public async Task RunAsync(CancellationToken ct)
    {
        Publish(ConnectionState.Searching, stale: false, error: null);
        while (!ct.IsCancellationRequested)
        {
            var started = DateTimeOffset.UtcNow;
            await RunCycleAsync(ct).ConfigureAwait(false);
            var wait = _options.Interval - (DateTimeOffset.UtcNow - started);
            if (wait > TimeSpan.Zero)
            {
                try { await Task.Delay(wait, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
            }
        }
    }

    public async Task RunCycleAsync(CancellationToken ct)
    {
        try
        {
            _latest = await _client.ReadStatusAsync(ct).ConfigureAwait(false);
            _lastSuccess = _latest.TimestampUtc;
            _failedCycles = 0;
            if (_cycle++ % Math.Max(1, _options.WifiEveryCycles) == 0)
            {
                try { _wifi = await _client.ReadWifiAsync(ct).ConfigureAwait(false); }
                catch (StationException) { }
            }
            Publish(ConnectionState.Online, stale: false, error: null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (LocalPortInUseException)
        {
            Publish(ConnectionState.ConfigError, stale: _latest is not null, error: "LocalPortInUse");
        }
        catch (System.Net.Sockets.SocketException e)
        {
            // The system refuses to send at all (macOS blocks the local network until the user allows it: "No route to host").
            // Waiting longer does not help, so the station is reported unreachable at once.
            _failedCycles = Math.Max(_failedCycles + 1, _options.FailedCyclesForOffline);
            Publish(ConnectionState.Offline, stale: true, error: "NetworkBlocked:" + e.SocketErrorCode);
        }
        catch (StationException e)
        {
            _failedCycles++;
            var state = _failedCycles >= _options.FailedCyclesForOffline ? ConnectionState.Offline : ConnectionState.Degraded;
            Publish(state, stale: true, error: e.GetType().Name);
        }
    }

    private void Publish(ConnectionState state, bool stale, string? error)
        => Updated?.Invoke(new MonitorUpdate(state, _latest, _lastSuccess, stale, _wifi, error));
}
