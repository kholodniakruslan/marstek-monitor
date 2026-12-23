using Marstek.Monitor.Core.Model;

namespace Marstek.Monitor.Core.Insights;

/// <summary>Estimated time until the usable energy is used up, from an exponential moving average of the load.</summary>
public sealed class RemainingTimeEstimator
{
    public static readonly TimeSpan Tau = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan MaxGap = TimeSpan.FromMinutes(10);
    private double? _ema;
    private DateTimeOffset? _last;

    public void Add(DateTimeOffset at, double loadW)
    {
        if (_ema is null || _last is null || at - _last > MaxGap)
        {
            _ema = loadW;
        }
        else
        {
            var dt = (at - _last.Value).TotalSeconds;
            var alpha = 1 - Math.Exp(-dt / Tau.TotalSeconds);
            _ema += alpha * (loadW - _ema);
        }
        _last = at;
    }

    public double? SmoothedLoadW => _ema;

    /// <summary>Null when not discharging, load is at or below 5 W, or data is missing.</summary>
    public TimeSpan? Estimate(StationSnapshot s, PowerState state, double reserveSocPercent)
    {
        if (state != PowerState.Discharging || _ema is not { } load || load <= PowerStateTracker.IdleLoadW) return null;
        if (s.RemainingWh is not { } remaining || s.RatedWh is not { } rated) return null;
        var usable = remaining - rated * reserveSocPercent / 100.0;
        if (usable <= 0) return TimeSpan.Zero;
        return TimeSpan.FromHours(usable / load);
    }
}
