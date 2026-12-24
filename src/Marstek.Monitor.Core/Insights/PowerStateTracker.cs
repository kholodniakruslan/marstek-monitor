using Marstek.Monitor.Core.Model;

namespace Marstek.Monitor.Core.Insights;

/// <summary>
/// Derives a power state from snapshots. Rules v0 are a hypothesis, built from one observed state (discharge during
/// an outage). The sign of power fields is not defined by the station spec, so charging is detected from the trend of
/// remaining energy. A clearly negative grid power is used only as the charge power, once the trend says charging. To be replaced after Calibration C2 (see the plan).
/// </summary>
public sealed class PowerStateTracker
{
    public const double IdleLoadW = 5;
    public const double TrendWh = 3;
    private const int Window = 6;
    private readonly Queue<double> _remaining = new();
    private readonly Queue<double> _soc = new();
    private readonly Queue<(DateTimeOffset At, double Wh)> _longRemaining = new();
    private static readonly TimeSpan RateWindow = TimeSpan.FromMinutes(3);

    /// <summary>
    /// Estimated charging power in W from the growth of remaining energy over the last minutes; 0 when not charging
    /// or when there is not enough data yet. An estimate only: the station reports no battery power.
    /// </summary>
    public double ChargeW { get; private set; }

    public PowerState Update(StationSnapshot s)
    {
        if (s.RemainingWh is { } r)
        {
            Push(_remaining, r);
            _longRemaining.Enqueue((s.TimestampUtc, r));
            while (_longRemaining.Count > 0 && s.TimestampUtc - _longRemaining.Peek().At > RateWindow) _longRemaining.Dequeue();
        }
        if (s.SocPercent is { } p) Push(_soc, p);

        var trend = Trend();
        if (trend > 0)
        {
            // ASSUMPTION (not yet observed): power flowing into the station on the grid port is a negative number.
            // It only supplies the charge power; the state itself comes from the energy trend.
            ChargeW = s.GridW is < -IdleLoadW ? -s.GridW.Value : EstimateRate();
            return PowerState.Charging;
        }
        ChargeW = 0;

        var load = s.LoadW ?? 0;
        var grid = s.GridW ?? 0;
        if (load > IdleLoadW && grid == 0) return PowerState.Discharging;
        if (trend < 0 && load > IdleLoadW) return PowerState.Discharging;
        if (load <= IdleLoadW) return PowerState.Idle;
        return PowerState.Unknown;
    }

    private double EstimateRate()
    {
        if (_longRemaining.Count < 2) return 0;
        var (t0, w0) = _longRemaining.Peek();
        var (t1, w1) = _longRemaining.Last();
        var hours = (t1 - t0).TotalHours;
        return hours * 3600 < 60 ? 0 : Math.Max(0, (w1 - w0) / hours);
    }

    private static void Push(Queue<double> q, double v)
    {
        q.Enqueue(v);
        while (q.Count > Window) q.Dequeue();
    }

    /// <summary>+1 rising, -1 falling, 0 flat or not enough data.</summary>
    private int Trend()
    {
        if (_remaining.Count >= 3)
        {
            var delta = _remaining.Last() - _remaining.First();
            return delta > TrendWh ? 1 : delta < -TrendWh ? -1 : 0;
        }
        if (_soc.Count >= 3)
        {
            var delta = _soc.Last() - _soc.First();
            return delta > 0 ? 1 : delta < 0 ? -1 : 0;
        }
        return 0;
    }
}
