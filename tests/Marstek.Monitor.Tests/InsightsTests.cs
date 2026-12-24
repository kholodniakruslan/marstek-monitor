using Marstek.Monitor.Core.Insights;
using Marstek.Monitor.Core.Model;

namespace Marstek.Monitor.Tests;

public class InsightsTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

    private static StationSnapshot Snap(DateTimeOffset at, double soc = 74, double remaining = 3793, double load = 144, double grid = 0)
        => new(at, soc, remaining, 5120, load, grid, 0, 31, true, true, new EnergyCounters(0, 0, 0, 0));

    private static MonitorUpdate Update(ConnectionState state, StationSnapshot? s = null)
        => new(state, s, s?.TimestampUtc, state != ConnectionState.Online, null, null);

    [Fact] // T20
    public void Observed_outage_sample_is_discharging()
    {
        var tracker = new PowerStateTracker();
        Assert.Equal(PowerState.Discharging, tracker.Update(Snap(T0)));
    }

    [Fact]
    public void Charge_power_is_estimated_from_energy_growth_and_zero_when_not_charging()
    {
        var tracker = new PowerStateTracker();
        // +10 Wh every 30 s = 1200 W
        for (var i = 0; i < 6; i++) tracker.Update(Snap(T0.AddSeconds(i * 30), remaining: 3000 + i * 10, load: 0, grid: 1200));
        Assert.InRange(tracker.ChargeW, 1100, 1300);

        var idle = new PowerStateTracker();
        for (var i = 0; i < 6; i++) idle.Update(Snap(T0.AddSeconds(i * 30), load: 0));
        Assert.Equal(0, idle.ChargeW);
    }

    [Fact]
    public void Charging_uses_the_negative_grid_power_as_charge_power()
    {
        var tracker = new PowerStateTracker();
        PowerState last = PowerState.Unknown;
        for (var i = 0; i < 4; i++) last = tracker.Update(Snap(T0.AddSeconds(i * 30), remaining: 3000 + i * 10, load: 0, grid: -800));
        Assert.Equal(PowerState.Charging, last);
        Assert.Equal(800, tracker.ChargeW);
    }

    [Fact]
    public void Negative_grid_power_alone_does_not_make_charging()
    {
        var cold = new PowerStateTracker();
        Assert.NotEqual(PowerState.Charging, cold.Update(Snap(T0, load: 0, grid: -800)));
        var flat = new PowerStateTracker();
        PowerState last = PowerState.Unknown;
        for (var i = 0; i < 6; i++) last = flat.Update(Snap(T0.AddSeconds(i * 30), load: 0, grid: -800));
        Assert.NotEqual(PowerState.Charging, last);
    }

    [Fact]
    public void Negative_grid_power_with_falling_energy_is_not_charging()
    {
        var tracker = new PowerStateTracker();
        PowerState last = PowerState.Unknown;
        for (var i = 0; i < 6; i++) last = tracker.Update(Snap(T0.AddSeconds(i * 30), remaining: 3800 - i * 10, load: 0, grid: -800));
        Assert.NotEqual(PowerState.Charging, last);
        Assert.Equal(0, tracker.ChargeW);
    }

    [Fact]
    public void Rising_remaining_energy_is_charging_without_power_sign()
    {
        var tracker = new PowerStateTracker();
        PowerState last = PowerState.Unknown;
        for (var i = 0; i < 4; i++) last = tracker.Update(Snap(T0.AddSeconds(i * 10), remaining: 3000 + i * 10, load: 0, grid: 2000));
        Assert.Equal(PowerState.Charging, last);
    }

    [Fact]
    public void No_load_and_flat_energy_is_idle()
    {
        var tracker = new PowerStateTracker();
        PowerState last = PowerState.Unknown;
        for (var i = 0; i < 4; i++) last = tracker.Update(Snap(T0.AddSeconds(i * 10), load: 0));
        Assert.Equal(PowerState.Idle, last);
    }

    [Fact] // T18
    public void Estimate_matches_hand_computed_value()
    {
        var est = new RemainingTimeEstimator();
        est.Add(T0, 100);
        var s = Snap(T0, remaining: 2000);
        var t = est.Estimate(s, PowerState.Discharging, reserveSocPercent: 0);
        Assert.Equal(TimeSpan.FromHours(20), t); // 2000 Wh / 100 W
        var withReserve = est.Estimate(s, PowerState.Discharging, reserveSocPercent: 10); // 2000 - 512 = 1488 Wh
        Assert.Equal(TimeSpan.FromHours(14.88), withReserve);
    }

    [Fact] // T19
    public void Estimate_is_hidden_under_five_watts_or_when_not_discharging()
    {
        var est = new RemainingTimeEstimator();
        est.Add(T0, 4);
        Assert.Null(est.Estimate(Snap(T0), PowerState.Discharging, 0));
        est.Add(T0.AddSeconds(10), 200);
        Assert.Null(est.Estimate(Snap(T0), PowerState.Charging, 0));
    }

    [Fact] // T19
    public void Ema_resets_after_a_gap_longer_than_ten_minutes()
    {
        var est = new RemainingTimeEstimator();
        est.Add(T0, 1000);
        est.Add(T0.AddMinutes(11), 100);
        Assert.Equal(100, est.SmoothedLoadW);
    }

    [Fact]
    public void Ema_moves_toward_new_load()
    {
        var est = new RemainingTimeEstimator();
        est.Add(T0, 100);
        est.Add(T0.AddMinutes(5), 200);
        Assert.InRange(est.SmoothedLoadW!.Value, 163, 164); // alpha = 1 - e^-1
    }

    [Fact] // T21
    public void Low_charge_fires_once_and_rearms_at_threshold_plus_five()
    {
        var engine = new AlertEngine(new AlertSettings(), T0);
        var now = T0.AddMinutes(1);
        List<AlertEvent> events = new();
        void Feed(double soc, int offsetMin) =>
            events.AddRange(engine.Process(Update(ConnectionState.Online, Snap(now, soc: soc)), PowerState.Idle, now.AddMinutes(offsetMin)));

        Feed(30, 0); Feed(19, 1); Feed(18, 2); Feed(22, 3); Feed(19, 4); // 22 is under 25, no re-arm
        Assert.Single(events, e => e.Kind == AlertKind.LowCharge);
        Feed(26, 5); Feed(19, 6);
        Assert.Equal(2, events.Count(e => e.Kind == AlertKind.LowCharge));
    }

    [Fact] // T22
    public void Connection_alerts_once_per_episode()
    {
        var engine = new AlertEngine(new AlertSettings(), T0);
        var now = T0.AddMinutes(1);
        var s = Snap(now);
        var ev = new List<AlertEvent>();
        ev.AddRange(engine.Process(Update(ConnectionState.Offline, s), PowerState.Unknown, now));
        ev.AddRange(engine.Process(Update(ConnectionState.Offline, s), PowerState.Unknown, now.AddSeconds(10)));
        ev.AddRange(engine.Process(Update(ConnectionState.Online, s), PowerState.Idle, now.AddSeconds(20)));
        Assert.Equal(new[] { AlertKind.ConnectionLost, AlertKind.ConnectionRestored }, ev.Select(e => e.Kind));
    }

    [Fact] // T22
    public void Nothing_fires_during_startup_grace_and_state_is_remembered()
    {
        var engine = new AlertEngine(new AlertSettings(), T0);
        var inGrace = T0.AddSeconds(5);
        var e1 = engine.Process(Update(ConnectionState.Online, Snap(inGrace, soc: 10)), PowerState.Idle, inGrace);
        Assert.Empty(e1);
        var later = T0.AddMinutes(2);
        var e2 = engine.Process(Update(ConnectionState.Online, Snap(later, soc: 9)), PowerState.Idle, later);
        Assert.Empty(e2); // already low at start: no notification for the same episode
    }

    [Fact]
    public void On_battery_alert_is_off_by_default_and_fires_when_enabled()
    {
        foreach (var enabled in new[] { false, true })
        {
            var engine = new AlertEngine(new AlertSettings { NotifyOnBattery = enabled }, T0);
            var t = T0.AddMinutes(1);
            var ev = new List<AlertEvent>();
            ev.AddRange(engine.Process(Update(ConnectionState.Online, Snap(t, load: 0)), PowerState.Idle, t));
            ev.AddRange(engine.Process(Update(ConnectionState.Online, Snap(t, load: 150)), PowerState.Discharging, t.AddSeconds(10)));
            ev.AddRange(engine.Process(Update(ConnectionState.Online, Snap(t, load: 150)), PowerState.Discharging, t.AddSeconds(20)));
            Assert.Equal(enabled ? 1 : 0, ev.Count(e => e.Kind == AlertKind.OnBattery));
        }
    }
}
