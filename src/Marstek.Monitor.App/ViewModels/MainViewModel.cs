using Marstek.Monitor.Core.Insights;
using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Threading;
using Marstek.Monitor.App.Localization;
using Marstek.Monitor.App.Services;
using Marstek.Monitor.Core.Model;

namespace Marstek.Monitor.App.ViewModels;

public sealed record DetailRow(string Label, string Value);

/// <summary>Presentation state shared by the main window, the mini window and the menu bar item.</summary>
public sealed class MainViewModel : ObservableBase
{
    private LiveState? _live;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };

    private double _socValue;
    private string _socText = "\u2014";
    private string _stateText = "";
    private string _powerText = "\u2014";
    private string _chargeText = "0 W";
    private bool _flowCharging;
    private bool _flowDischarging;
    private bool _hasPower;
    private string _powerCaption = "";
    private string _remainingText = "\u2014";
    private string _remainingCaption = "";
    private string _temperatureText = "\u2014";
    private string _energyText = "\u2014";
    private string _connectionText = "";
    private string _updatedText = "";
    private string _stationName = "";
    private string _stateClass = "offline";
    private bool _showOnboarding;
    private bool _isOffline;
    private bool _isConnecting;
    private bool _isCharging;
    private bool _showLocalNetworkButton;
    private bool _hasWarning;
    private string _warningText = "";

    public ObservableCollection<DetailRow> Details { get; } = new();

    public double SocValue { get => _socValue; private set => Set(ref _socValue, value); }
    public string SocText { get => _socText; private set => Set(ref _socText, value); }
    public string StateText { get => _stateText; private set => Set(ref _stateText, value); }
    public string PowerText { get => _powerText; private set => Set(ref _powerText, value); }
    /// <summary>"0 W" when not charging, otherwise the estimated charging power ("~230 W").</summary>
    public string ChargeText { get => _chargeText; private set => Set(ref _chargeText, value); }
    public bool FlowCharging { get => _flowCharging; private set => Set(ref _flowCharging, value); }
    public bool FlowDischarging { get => _flowDischarging; private set => Set(ref _flowDischarging, value); }
    public bool HasPower { get => _hasPower; private set => Set(ref _hasPower, value); }
    public string PowerCaption { get => _powerCaption; private set => Set(ref _powerCaption, value); }
    public string RemainingText { get => _remainingText; private set => Set(ref _remainingText, value); }
    public string RemainingCaption { get => _remainingCaption; private set => Set(ref _remainingCaption, value); }
    public string TemperatureText { get => _temperatureText; private set => Set(ref _temperatureText, value); }
    public string EnergyText { get => _energyText; private set => Set(ref _energyText, value); }
    public string ConnectionText { get => _connectionText; private set => Set(ref _connectionText, value); }
    public string UpdatedText { get => _updatedText; private set => Set(ref _updatedText, value); }
    public string StationName { get => _stationName; private set => Set(ref _stationName, value); }
    /// <summary>good | warn | bad | charging | offline: drives colours through style classes.</summary>
    public string StateClass { get => _stateClass; private set => Set(ref _stateClass, value); }
    public bool ShowOnboarding { get => _showOnboarding; set => Set(ref _showOnboarding, value); }
    public bool IsOffline { get => _isOffline; private set => Set(ref _isOffline, value); }
    /// <summary>No data yet and the station is not known to be unreachable: show the loader.</summary>
    public bool IsConnecting { get => _isConnecting; private set => Set(ref _isConnecting, value); }
    public bool IsCharging { get => _isCharging; private set => Set(ref _isCharging, value); }
    /// <summary>macOS only: offers a button that opens System Settings at the Local Network page.</summary>
    public bool ShowLocalNetworkButton { get => _showLocalNetworkButton; private set => Set(ref _showLocalNetworkButton, value); }
    public bool HasWarning { get => _hasWarning; private set => Set(ref _hasWarning, value); }
    public string WarningText { get => _warningText; private set => Set(ref _warningText, value); }
    // taskbar strip / menu bar readout: fixed pieces, so the view can keep them in fixed columns
    public bool StripOffline { get; private set; }
    public string StripPercent { get; private set; } = "\u2014";
    public double StripLevel { get; private set; }
    public string StripUp { get; private set; } = "\u2191 0 W";
    public bool StripUpActive { get; private set; }
    public string StripDown { get; private set; } = "\u2193 0 W";
    public bool StripDownActive { get; private set; }
    /// <summary>"until full 7 min" or "until empty 8 h 20 min" (while charging with a load the energy still rises, so it is "until full"); empty when there is nothing to say. Offline: "last seen 94% 12:41".</summary>
    public string StripTime { get; private set; } = "";
    public string StripNoLink { get; private set; } = "";
    public string AccessibleSummary => $"{SocText}, {StateText}, {PowerText}";

    /// <summary>Text for the menu bar: "74% · 144 W".</summary>
    public string MenuBarText { get; private set; } = "\u2014";
    public string BatterySymbol { get; private set; } = "battery.50percent";
    public LiveState? Live => _live;

    public double LowThreshold { get; set; } = 20;

    public MainViewModel()
    {
        Loc.Instance.PropertyChanged += OnLocChanged;
        _clock.Tick += (_, _) => RefreshTimeText();
        _clock.Start();
        Recompute();
    }

    public void Apply(LiveState live)
    {
        _live = live;
        Recompute();
    }

    private void OnLocChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == "Item[]") Dispatcher.UIThread.Post(Recompute);
    }

    private void Recompute()
    {
        var l = Loc.Instance;
        var snap = _live?.Update.Latest;
        var state = _live?.Update.State ?? ConnectionState.Searching;
        var stale = _live?.Update.IsStale ?? true;
        IsOffline = state is ConnectionState.Offline or ConnectionState.ConfigError;
        IsConnecting = snap is null && !IsOffline;

        StationName = _live?.Station?.Device ?? l["main.stationDefault"];

        if (state == ConnectionState.Offline)
        {
            // a cross instead of stale numbers: typical case is the station switched off after a full charge
            SocValue = 0;
            SocText = "\u2715";
        }
        else if (snap?.SocPercent is { } soc)
        {
            SocValue = soc;
            SocText = $"{Math.Round(soc):0}%";
        }
        else
        {
            SocValue = 0;
            SocText = "\u2014";
        }

        var power = _live?.Power ?? PowerState.Unknown;
        StateText = state switch
        {
            ConnectionState.Searching => l["conn.connecting"],
            ConnectionState.ConfigError => l["conn.configError"],
            ConnectionState.Offline => l["conn.notFound"],
            _ => power switch
            {
                PowerState.Discharging => l["power.discharging"],
                PowerState.Charging => l["power.charging"],
                PowerState.Idle => l["power.idle"],
                _ => l["power.unknown"],
            },
        };

        PowerText = Formatting.Watts(snap?.LoadW is { } lw ? Math.Max(0, lw) : null);
        FlowCharging = state == ConnectionState.Online && power == PowerState.Charging;
        FlowDischarging = state == ConnectionState.Online && (snap?.LoadW ?? 0) > PowerStateTracker.IdleLoadW;
        HasPower = snap is not null;
        ChargeText = FlowCharging && _live!.ChargeW > PowerStateTracker.IdleLoadW ? "~" + Formatting.Watts(_live.ChargeW) : "0 W";
        PowerCaption = power == PowerState.Charging ? l["main.charging"] : l["main.load"];

        if (_live?.Remaining is { } remaining)
        {
            RemainingText = Formatting.Duration(remaining);
            RemainingCaption = l["main.remainingOnBattery"];
        }
        else if (power == PowerState.Charging && snap is { RemainingWh: { } have, RatedWh: { } full }
                 && _live!.ChargeW > PowerStateTracker.IdleLoadW && full > have)
        {
            RemainingText = Formatting.Duration(TimeSpan.FromHours((full - have) / _live.ChargeW));
            RemainingCaption = l["main.untilFull"];
        }
        else
        {
            RemainingText = power == PowerState.Discharging || power == PowerState.Idle ? l["main.stable"] : "\u2014";
            RemainingCaption = l["main.remaining"];
        }

        TemperatureText = snap?.BatteryTempC is { } t ? $"{t:0.#} \u00b0C" : "\u2014";
        EnergyText = snap?.RemainingWh is { } wh && snap.RatedWh is { } rated
            ? $"{Formatting.Kwh(wh)} / {Formatting.Kwh(rated)}" : "\u2014";

        StateClass = state is ConnectionState.Offline or ConnectionState.ConfigError or ConnectionState.Searching || snap is null
            ? "offline"
            : power == PowerState.Charging ? "charging"
            : snap?.SocPercent is { } s && s < LowThreshold ? "bad"
            : snap?.SocPercent is { } s2 && s2 < 50 ? "warn" : "good";

        // macOS silently blocks UDP to the LAN until the user allows "Local Network"; it looks exactly like an offline station
        var maybeBlocked = OperatingSystem.IsMacOS() && snap is null && state == ConnectionState.Offline;
        ShowLocalNetworkButton = maybeBlocked;
        HasWarning = _live?.StorageWarning is not null || state == ConnectionState.ConfigError || maybeBlocked;
        WarningText = state == ConnectionState.ConfigError ? l["warn.portInUse"] : maybeBlocked ? l["warn.localNetwork"] : l["warn.storage"];

        var wifi = _live?.Update.Wifi;
        Details.Clear();
        if (_live?.Station is { } st)
        {
            Details.Add(new DetailRow(l["details.device"], st.Device));
            if (st.Firmware is { } fw) Details.Add(new DetailRow(l["details.firmware"], fw.ToString()));
        }
        if (wifi?.Address is { } addr) Details.Add(new DetailRow(l["details.address"], addr));
        if (wifi?.RssiDbm is { } rssi) Details.Add(new DetailRow(l["details.wifi"], $"{rssi} dBm"));
        if (snap is not null)
        {
            Details.Add(new DetailRow(l["details.gridIn"], $"{Formatting.Kwh(snap.Counters.GridInWh)} kWh"));
            Details.Add(new DetailRow(l["details.gridOut"], $"{Formatting.Kwh(snap.Counters.GridOutWh)} kWh"));
        }

        IsCharging = state == ConnectionState.Online && power == PowerState.Charging;
        ComputeStrip(snap, state, l);
        MenuBarText = StripOffline ? "\u2715 " + StripNoLink
            : IsConnecting ? "\u2026"
            : snap?.SocPercent is null ? "\u2014"
            : StripPercent
              + (StripUpActive ? " \u00b7 " + StripUp : "") + (StripDownActive ? (StripUpActive ? " " : " \u00b7 ") + StripDown : "")
              + (StripTime.Length > 0 ? " \u00b7 " + StripTime : "");
        BatterySymbol = IsOffline ? "xmark.circle" : SymbolFor(snap?.SocPercent);

        RefreshTimeText();
        Raise(nameof(MenuBarText));
        foreach (var n in new[] { nameof(StripOffline), nameof(StripPercent), nameof(StripLevel), nameof(StripUp), nameof(StripUpActive), nameof(StripDown), nameof(StripDownActive), nameof(StripTime), nameof(StripNoLink) }) Raise(n);
        Raise(nameof(BatterySymbol));
        Raise(nameof(AccessibleSummary));
        Changed?.Invoke();
    }

    public event Action? Changed;

    private void RefreshTimeText()
    {
        var l = Loc.Instance;
        if (_live?.Update.LastSuccessUtc is { } last)
        {
            var ago = Formatting.Ago(DateTimeOffset.UtcNow - last);
            UpdatedText = Loc.F("main.updated", ago);
            ConnectionText = IsOffline ? Loc.F("main.lastSeen", last.ToLocalTime().ToString("t")) : l["conn.online"];
        }
        else
        {
            UpdatedText = "";
            ConnectionText = IsConnecting ? l["conn.connecting"] : l["conn.offline"];
        }
    }

    private void ComputeStrip(StationSnapshot? snap, ConnectionState state, Loc l)
    {
        StripOffline = state is ConnectionState.Offline or ConnectionState.ConfigError;
        StripNoLink = l["strip.noLink"];
        StripLevel = Math.Clamp((snap?.SocPercent ?? 0) / 100, 0, 1);
        StripPercent = snap?.SocPercent is { } p ? $"{Math.Round(p):0}%" : "\u2014";
        StripUpActive = FlowCharging && _live!.ChargeW > PowerStateTracker.IdleLoadW;
        StripUp = $"\u2191 {(StripUpActive ? Math.Round(_live!.ChargeW) : 0):0} W";
        StripDownActive = FlowDischarging;
        StripDown = $"\u2193 {(StripDownActive ? Math.Round(Math.Max(0, snap?.LoadW ?? 0)) : 0):0} W";

        if (StripOffline)
        {
            var seen = _live?.Update.LastSuccessUtc;
            StripTime = seen is { } at && snap?.SocPercent is not null
                ? Loc.F("strip.lastSeen", StripPercent, at.ToLocalTime().ToString("t")) : "";
        }
        else if (StripDownActive && _live?.Remaining is { } left) StripTime = $"{l["strip.untilEmpty"]} {Formatting.Duration(left)}";
        else if (StripUpActive && snap is { RemainingWh: { } have, RatedWh: { } full } && full > have)
            StripTime = $"{l["strip.untilFull"]} {Formatting.Duration(TimeSpan.FromHours((full - have) / _live!.ChargeW))}";
        else StripTime = "";
    }

    private static string SymbolFor(double? soc) => soc switch
    {
        null => "battery.0percent",
        >= 88 => "battery.100percent",
        >= 63 => "battery.75percent",
        >= 38 => "battery.50percent",
        >= 13 => "battery.25percent",
        _ => "battery.0percent",
    };
}
