using System.Net;
using Marstek.Monitor.App.Localization;
using Marstek.Monitor.App.Settings;
using Marstek.Monitor.Core.Insights;
using Marstek.Monitor.Core.Model;
using Marstek.Monitor.Core.Polling;
using Marstek.Monitor.Core.Protocol;
using Marstek.Monitor.Storage;

namespace Marstek.Monitor.App.Services;

/// <summary>Everything the UI needs in one value: the update plus derived power state and estimate.</summary>
public sealed record LiveState(
    MonitorUpdate Update, PowerState Power, TimeSpan? Remaining, double? SmoothedLoadW, string? StorageWarning, StationInfo? Station, double ChargeW = 0);

/// <summary>Owns the polling pipeline: client, polling, derived values, history, alerts and notifications.</summary>
public sealed class MonitorHost : IAsyncDisposable
{
    private readonly SampleStore _store;
    private readonly INotifier _notifier;
    private AppSettings _settings;
    private CancellationTokenSource? _cts;
    private Task? _run;
    private UdpStationClient? _client;
    private PowerStateTracker _tracker = new();
    private RemainingTimeEstimator _estimator = new();
    private AlertEngine _alerts;
    private Timer? _housekeeping;
    private string? _storageWarning;
    private LiveState? _current;

    public event Action<LiveState>? Changed;
    /// <summary>Raised when the station was found again under a new IP (router gave it another address).</summary>
    public event Action<string>? AddressChanged;
    private DateTimeOffset _lastRediscovery = DateTimeOffset.MinValue;
    private int _rediscovering;
    public LiveState? Current => _current;
    public StationInfo? Station { get; private set; }
    public SampleStore Store => _store;

    public MonitorHost(AppSettings settings, SampleStore store, INotifier notifier)
    {
        _settings = settings;
        _store = store;
        _notifier = notifier;
        _alerts = NewAlertEngine();
    }

    public void Start()
    {
        Stop();
        if (string.IsNullOrWhiteSpace(_settings.StationAddress) || !IPAddress.TryParse(_settings.StationAddress, out var ip)) return;

        _tracker = new PowerStateTracker();
        _estimator = new RemainingTimeEstimator();
        _alerts = NewAlertEngine();
        _client = new UdpStationClient(new StationEndpoint(ip, _settings.StationPort));
        var polling = new PollingService(_client, new PollingOptions { Interval = TimeSpan.FromSeconds(_settings.PollIntervalSeconds) });
        polling.Updated += OnUpdated;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _run = Task.Run(() => polling.RunAsync(ct), ct);
        _housekeeping = new Timer(_ => Housekeep(), null, TimeSpan.Zero, TimeSpan.FromHours(6));
    }

    public void Apply(AppSettings settings)
    {
        _settings = settings;
        Start();
    }

    public void Stop()
    {
        _housekeeping?.Dispose();
        _housekeeping = null;
        _cts?.Cancel();
        try { _run?.Wait(TimeSpan.FromSeconds(3)); } catch (AggregateException) { }
        _client?.DisposeAsync().AsTask().Wait(1000);
        _client = null;
        _cts?.Dispose();
        _cts = null;
        _run = null;
    }

    private AlertEngine NewAlertEngine() => new(new AlertSettings
    {
        LowChargeThresholdPercent = _settings.LowChargeThresholdPercent,
        NotifyLowCharge = _settings.NotifyLowCharge,
        NotifyConnection = _settings.NotifyConnection,
        NotifyOnBattery = _settings.NotifyOutage,
    }, DateTimeOffset.UtcNow);

    private void OnUpdated(MonitorUpdate update)
    {
        var power = _current?.Power ?? PowerState.Unknown;
        TimeSpan? remaining = null;
        if (update.State == ConnectionState.Online && update.Latest is { } snap)
        {
            power = _tracker.Update(snap);
            _estimator.Add(snap.TimestampUtc, Math.Max(0, snap.LoadW ?? 0));   // a decoded negative reading is not a load
            remaining = _estimator.Estimate(snap, power, _settings.ReserveSocPercent);
            try { _store.Append(snap); _storageWarning = null; }
            catch (Exception) { _storageWarning = "storage"; }
        }

        if (update.State == ConnectionState.Offline) TryRediscover();

        foreach (var alert in _alerts.Process(update, power, DateTimeOffset.UtcNow)) Notify(alert);

        var state = new LiveState(update, power, remaining, _estimator.SmoothedLoadW, _storageWarning, Station, power == PowerState.Charging ? _tracker.ChargeW : 0);
        _current = state;
        Changed?.Invoke(state);
    }

    /// <summary>
    /// Offline for a while: the station may have a new IP. Look for it once a minute; with exactly one station found,
    /// switch to it. The discovery socket needs port 30000, so polling is paused for the few seconds it takes.
    /// </summary>
    private void TryRediscover()
    {
        if (DateTimeOffset.UtcNow - _lastRediscovery < TimeSpan.FromMinutes(1)) return;
        if (Interlocked.Exchange(ref _rediscovering, 1) == 1) return;
        _lastRediscovery = DateTimeOffset.UtcNow;
        _ = Task.Run(async () =>
        {
            try
            {
                Stop();
                var found = await DiscoverAsync(_settings.StationPort, CancellationToken.None);
                if (found.Count == 1 && found[0].Address != _settings.StationAddress)
                {
                    AddressChanged?.Invoke(found[0].Address);
                    return;
                }
            }
            catch (Exception) { /* keep the old address */ }
            finally { Interlocked.Exchange(ref _rediscovering, 0); }
            Start();
        });
    }

    private void Notify(AlertEvent alert)
    {
        var title = Loc.Instance["app.name"];
        var body = alert.Kind switch
        {
            AlertKind.LowCharge => Loc.F("alert.lowCharge", Math.Round(alert.SocPercent ?? 0)),
            AlertKind.ConnectionLost => Loc.Instance["alert.connectionLost"],
            AlertKind.ConnectionRestored => Loc.Instance["alert.connectionRestored"],
            AlertKind.OnBattery => Loc.Instance["alert.onBattery"],
            AlertKind.MainsRestored => Loc.Instance["alert.mainsRestored"],
            _ => "",
        };
        _notifier.Show(title, body);
    }

    private void Housekeep()
    {
        try { _store.FoldOldSamples(DateTimeOffset.UtcNow, TimeSpan.FromDays(7)); }
        catch (Exception) { _storageWarning = "storage"; }
    }

    /// <summary>Broadcast discovery used by onboarding and settings.</summary>
    public static Task<IReadOnlyList<StationInfo>> DiscoverAsync(int port, CancellationToken ct)
        => StationDiscovery.DiscoverAsync(port, TimeSpan.FromSeconds(3), ct: ct);

    public async ValueTask DisposeAsync()
    {
        Stop();
        await Task.CompletedTask;
    }
}
