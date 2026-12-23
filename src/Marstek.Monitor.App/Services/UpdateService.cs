namespace Marstek.Monitor.App.Services;

public enum UpdateState { Disabled, Idle, Checking, Downloading, Ready, UpToDate, Failed }

/// <summary>Where updates come from. The only implementation that touches Velopack is <see cref="VelopackUpdateSource"/>.</summary>
public interface IUpdateSource
{
    /// <summary>False for a dev run that was not installed by the installer.</summary>
    bool IsInstalled { get; }
    /// <summary>Version of a newer release, or null when up to date.</summary>
    Task<string?> CheckAsync(CancellationToken ct);
    Task DownloadAsync(CancellationToken ct);
    void ApplyAndRestart();
}

/// <summary>
/// Checks for updates on a schedule (when automatic updates are on) or on demand, downloads them, and installs them
/// when the window is hidden. With the window open it only reports "ready" and waits for the user.
/// </summary>
public sealed class UpdateService : IDisposable
{
    private readonly IUpdateSource _source;
    private readonly Func<bool> _autoUpdate;
    private readonly Func<bool> _windowHidden;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Timer? _timer;

    public UpdateState State { get; private set; }
    public string? AvailableVersion { get; private set; }
    public string? Error { get; private set; }
    public string CurrentVersion { get; }
    public event Action? Changed;

    public UpdateService(IUpdateSource source, string currentVersion, Func<bool> autoUpdate, Func<bool> windowHidden)
    {
        _source = source;
        CurrentVersion = currentVersion;
        _autoUpdate = autoUpdate;
        _windowHidden = windowHidden;
        State = source.IsInstalled ? UpdateState.Idle : UpdateState.Disabled;
    }

    /// <summary>First check after <paramref name="firstDelay"/>, then every <paramref name="period"/>, only while automatic updates are on.</summary>
    public void StartSchedule(TimeSpan firstDelay, TimeSpan period)
    {
        if (State == UpdateState.Disabled) return;
        _timer = new Timer(_ => { if (_autoUpdate()) _ = CheckAsync(manual: false); }, null, firstDelay, period);
    }

    public async Task CheckAsync(bool manual, CancellationToken ct = default)
    {
        if (State == UpdateState.Disabled) return;
        if (!await _gate.WaitAsync(0, ct)) return;   // a check is already running
        try
        {
            if (State == UpdateState.Ready) { AutoApplyIfAllowed(); return; }
            Set(UpdateState.Checking);
            var version = await _source.CheckAsync(ct);
            if (version is null) { Set(UpdateState.UpToDate); return; }

            AvailableVersion = version;
            // automatic downloads only while the setting is on; a manual check always downloads
            Set(UpdateState.Downloading);
            await _source.DownloadAsync(ct);
            Set(UpdateState.Ready);
            AutoApplyIfAllowed();
        }
        catch (OperationCanceledException) { Set(UpdateState.Idle); }
        catch (Exception e)
        {
            Error = e.Message.Length > 200 ? e.Message[..200] : e.Message;
            Set(UpdateState.Failed);
        }
        finally { _gate.Release(); }
    }

    /// <summary>The user pressed "Restart to update".</summary>
    public void ApplyNow()
    {
        if (State == UpdateState.Ready) _source.ApplyAndRestart();
    }

    private void AutoApplyIfAllowed()
    {
        if (State == UpdateState.Ready && _autoUpdate() && _windowHidden()) _source.ApplyAndRestart();
    }

    private void Set(UpdateState state)
    {
        State = state;
        if (state != UpdateState.Failed) Error = null;
        Changed?.Invoke();
    }

    public void Dispose() => _timer?.Dispose();
}
