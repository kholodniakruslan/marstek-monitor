using System.Net;
using Avalonia.Controls;
using Marstek.Monitor.App.Localization;
using Marstek.Monitor.App.Services;
using Marstek.Monitor.App.Settings;

namespace Marstek.Monitor.App.Views;

/// <summary>Settings page shown as a panel that slides over the main window.</summary>
public partial class SettingsView : UserControl
{
    private static readonly string[] Themes = ["system", "light", "dark"];
    private static readonly string[] Langs = ["system", "en", "uk", "ru"];

    private AppSettings _current = new();
    private UpdateService? _updates;

    public event Action? Closed;
    public event Action<AppSettings>? Saved;

    public SettingsView()
    {
        InitializeComponent();
        BackButton.Click += (_, _) => Closed?.Invoke();
        CancelButton.Click += (_, _) => Closed?.Invoke();
        SaveButton.Click += (_, _) => Save();
        CheckUpdateButton.Click += async (_, _) =>
        {
            if (_updates is not null) await _updates.CheckAsync(manual: true);
        };
    }

    public void Attach(UpdateService updates)
    {
        _updates = updates;
        updates.Changed += () => Avalonia.Threading.Dispatcher.UIThread.Post(RefreshUpdateStatus);
        RefreshUpdateStatus();
    }

    private void RefreshUpdateStatus()
    {
        var l = Loc.Instance;
        VersionText.Text = Loc.F("update.version", _updates?.CurrentVersion ?? AppVersion.Current);
        var state = _updates?.State ?? UpdateState.Disabled;
        UpdateStatus.Text = state switch
        {
            UpdateState.Checking => l["update.checking"],
            UpdateState.Downloading => Loc.F("update.downloading", _updates!.AvailableVersion ?? ""),
            UpdateState.Ready => Loc.F("update.ready", _updates!.AvailableVersion ?? ""),
            UpdateState.UpToDate => l["update.upToDate"],
            UpdateState.Failed => l["update.failed"],
            UpdateState.Disabled => l["update.disabled"],
            _ => "",
        };
        CheckUpdateButton.IsEnabled = state is not (UpdateState.Disabled or UpdateState.Checking or UpdateState.Downloading);
    }

    private List<ViewModels.DetailRow> _details = new();

    /// <summary>Rows of the "details" block (device, firmware, address, Wi-Fi, energy counters). Replaced only when they changed.</summary>
    public void SetDetails(IEnumerable<ViewModels.DetailRow> rows)
    {
        var list = rows.ToList();
        if (list.SequenceEqual(_details)) return;
        _details = list;
        DetailsList.ItemsSource = list;
    }

    /// <summary>Fills the controls from the settings (also after a language change, so the combo texts are current).</summary>
    public void Load(AppSettings current)
    {
        _current = current;
        Address.Text = current.StationAddress;
        Port.Value = current.StationPort;
        Interval.Value = current.PollIntervalSeconds;
        Threshold.Value = (decimal)current.LowChargeThresholdPercent;
        Reserve.Value = (decimal)current.ReserveSocPercent;
        NotifyLow.IsChecked = current.NotifyLowCharge;
        NotifyConn.IsChecked = current.NotifyConnection;
        NotifyOutage.IsChecked = current.NotifyOutage;
        ReduceMotion.IsChecked = current.ReduceMotion;
        TaskbarStrip.IsChecked = current.ShowTaskbarStrip;
        StripRow.IsVisible = OperatingSystem.IsWindows();
        Autostart.IsChecked = Services.Autostart.IsEnabled();
        AutoUpdate.IsChecked = current.AutoUpdate;
        RefreshUpdateStatus();

        ThemeBox.ItemsSource = Themes.Select(t => Loc.Instance[$"settings.theme.{t}"]).ToList();
        ThemeBox.SelectedIndex = Math.Max(0, Array.IndexOf(Themes, current.Theme));
        Language.ItemsSource = Langs.Select(l => l == "system" ? Loc.Instance["settings.theme.system"] : Loc.Instance[$"lang.{l}"]).ToList();
        Language.SelectedIndex = Math.Max(0, Array.IndexOf(Langs, current.Language));
    }

    private void Save()
    {
        var address = Address.Text?.Trim();
        _current.StationAddress = IPAddress.TryParse(address, out var ip) ? ip.ToString() : _current.StationAddress;
        _current.StationPort = (int)(Port.Value ?? 30000);
        _current.PollIntervalSeconds = (int)(Interval.Value ?? 10);
        _current.LowChargeThresholdPercent = (double)(Threshold.Value ?? 20);
        _current.ReserveSocPercent = (double)(Reserve.Value ?? 0);
        _current.NotifyLowCharge = NotifyLow.IsChecked == true;
        _current.NotifyConnection = NotifyConn.IsChecked == true;
        _current.NotifyOutage = NotifyOutage.IsChecked == true;
        _current.ReduceMotion = ReduceMotion.IsChecked == true;
        _current.ShowTaskbarStrip = TaskbarStrip.IsChecked == true;
        _current.LaunchAtLogin = Autostart.IsChecked == true;
        _current.AutoUpdate = AutoUpdate.IsChecked == true;
        _current.Theme = Themes[Math.Max(0, ThemeBox.SelectedIndex)];
        _current.Language = Langs[Math.Max(0, Language.SelectedIndex)];
        Saved?.Invoke(_current.Normalised());
        Closed?.Invoke();
    }
}
