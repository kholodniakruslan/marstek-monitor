using Marstek.Monitor.Core.Model;

namespace Marstek.Monitor.Core.Insights;

public enum AlertKind { LowCharge, ConnectionLost, ConnectionRestored, OnBattery, MainsRestored }

public sealed record AlertEvent(AlertKind Kind, DateTimeOffset AtUtc, double? SocPercent);

public sealed class AlertSettings
{
    public double LowChargeThresholdPercent { get; init; } = 20;
    public double RearmMarginPercent { get; init; } = 5;
    public bool NotifyLowCharge { get; init; } = true;
    public bool NotifyConnection { get; init; } = true;
    /// <summary>Experimental, off by default until Calibration C2 (see the plan).</summary>
    public bool NotifyOnBattery { get; init; }
    public TimeSpan StartupGrace { get; init; } = TimeSpan.FromSeconds(30);
}

/// <summary>Turns updates into alert events. Each kind fires once per episode and not during the startup grace period.</summary>
public sealed class AlertEngine
{
    private readonly AlertSettings _settings;
    private readonly DateTimeOffset _startedAt;
    private bool _lowFired;
    private bool _offlineFired;
    private bool _onBatteryFired;
    private PowerState? _previousPower;

    public AlertEngine(AlertSettings settings, DateTimeOffset startedAtUtc)
    {
        _settings = settings;
        _startedAt = startedAtUtc;
    }

    public IReadOnlyList<AlertEvent> Process(MonitorUpdate update, PowerState power, DateTimeOffset nowUtc)
    {
        var events = new List<AlertEvent>();
        var quiet = nowUtc - _startedAt < _settings.StartupGrace;
        void Emit(AlertKind kind, double? soc, bool enabled)
        {
            if (!quiet && enabled) events.Add(new AlertEvent(kind, nowUtc, soc));
        }

        var soc = update.Latest?.SocPercent;

        // connection
        if (update.State == ConnectionState.Offline && !_offlineFired)
        {
            _offlineFired = true;
            Emit(AlertKind.ConnectionLost, soc, _settings.NotifyConnection);
        }
        else if (update.State == ConnectionState.Online && _offlineFired)
        {
            _offlineFired = false;
            Emit(AlertKind.ConnectionRestored, soc, _settings.NotifyConnection);
        }

        if (update.State != ConnectionState.Online) return events;

        // low charge, with hysteresis
        if (soc is { } s)
        {
            if (s < _settings.LowChargeThresholdPercent && !_lowFired)
            {
                _lowFired = true;
                Emit(AlertKind.LowCharge, s, _settings.NotifyLowCharge);
            }
            else if (s >= _settings.LowChargeThresholdPercent + _settings.RearmMarginPercent)
            {
                _lowFired = false;
            }
        }

        // on battery (experimental)
        if (power == PowerState.Discharging && _previousPower is PowerState.Idle or PowerState.Charging && !_onBatteryFired)
        {
            _onBatteryFired = true;
            Emit(AlertKind.OnBattery, soc, _settings.NotifyOnBattery);
        }
        else if (_onBatteryFired && power is PowerState.Idle or PowerState.Charging)
        {
            _onBatteryFired = false;
            Emit(AlertKind.MainsRestored, soc, _settings.NotifyOnBattery);
        }
        _previousPower = power;
        return events;
    }
}
