using System.Net;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Marstek.Monitor.App.Controls;
using Marstek.Monitor.App.Localization;
using Marstek.Monitor.App.Services;
using Marstek.Monitor.App.Settings;
using Marstek.Monitor.App.ViewModels;
using Marstek.Monitor.Core.Model;
using Marstek.Monitor.Core.Protocol;

namespace Marstek.Monitor.App.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly MonitorHost _host;
    private readonly Func<AppSettings> _settings;
    private readonly Action<AppSettings> _saveSettings;
    private readonly HistoryChart _chart;
    private readonly DispatcherTimer _chartTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private CancellationTokenSource? _discovery;

    public bool AllowClose { get; set; }
    public event Action? OpenSettingsRequested;

    public MainWindow() => throw new InvalidOperationException("Use the constructor with dependencies");

    public MainWindow(MainViewModel vm, MonitorHost host, Func<AppSettings> settings, Action<AppSettings> saveSettings)
    {
        _vm = vm;
        _host = host;
        _settings = settings;
        _saveSettings = saveSettings;
        InitializeComponent();
        DataContext = vm;

        _chart = new HistoryChart(Plot, ChartEmpty, ChartHover, host.Store, k => Loc.Instance[k]);
        RangeDay.IsCheckedChanged += (_, _) => { if (RangeDay.IsChecked == true) _chart.SetRange(ChartRange.Day); };
        RangeWeek.IsCheckedChanged += (_, _) => { if (RangeWeek.IsChecked == true) _chart.SetRange(ChartRange.Week); };
        RangeMonth.IsCheckedChanged += (_, _) => { if (RangeMonth.IsChecked == true) _chart.SetRange(ChartRange.Month); };

        _vm.Changed += OnVmChanged;
        Ring.PropertyChanged += (_, e) => { if (e.Property == ChargeRing.ValueProperty) UpdatePercent(); };
        ActualThemeVariantChanged += (_, _) => _chart.Draw();
        _chartTimer.Tick += (_, _) => { if (IsVisible) _chart.Refresh(); };
        _chartTimer.Start();

        OpenLocalNetwork.Click += (_, _) =>
        {
            try { System.Diagnostics.Process.Start("open", "x-apple.systempreferences:com.apple.preference.security?Privacy_LocalNetwork"); }
            catch (Exception) { }
        };
        SettingsButton.Click += (_, _) => OpenSettingsRequested?.Invoke();
        SettingsPanel.Closed += () => HideSettings();
        SettingsPanel.Saved += s => _saveSettings(s);
        SearchAgain.Click += async (_, _) => await RunDiscoveryAsync();
        ConnectButton.Click += (_, _) => ConnectFromOnboarding();
        ManualIp.TextChanged += (_, _) => ConnectButton.IsEnabled = !string.IsNullOrWhiteSpace(ManualIp.Text) || FoundList.SelectedItem is not null;
        FoundList.SelectionChanged += (_, _) => ConnectButton.IsEnabled = FoundList.SelectedItem is not null || !string.IsNullOrWhiteSpace(ManualIp.Text);

        ApplyMotionSetting();
        OnVmChanged();
        _chart.Refresh();
        Opened += async (_, _) => { if (string.IsNullOrWhiteSpace(_settings().StationAddress)) await RunDiscoveryAsync(); };
    }

    public void ApplyMotionSetting()
    {
        Ring.Animate = !_settings().ReduceMotion;
        Flow.Animate = !_settings().ReduceMotion;
        Ring.Transitions = _settings().ReduceMotion
            ? new Transitions()
            : new Transitions { new DoubleTransition { Property = ChargeRing.ValueProperty, Duration = TimeSpan.FromMilliseconds(500), Easing = new Avalonia.Animation.Easings.CubicEaseOut() } };
    }

    private bool _settingsOpen;
    public bool IsSettingsOpen => _settingsOpen;

    /// <summary>Connects the update service: settings page status and the "update ready" banner.</summary>
    public void AttachUpdates(UpdateService updates)
    {
        SettingsPanel.Attach(updates);
        UpdateRestart.Click += (_, _) => updates.ApplyNow();
        updates.Changed += () => Dispatcher.UIThread.Post(() =>
        {
            UpdateBanner.IsVisible = updates.State == UpdateState.Ready;
            UpdateBannerText.Text = Loc.F("update.banner", updates.AvailableVersion ?? "");
        });
    }

    /// <summary>Slides the settings panel up from the bottom edge (a plain fade when motion is reduced).</summary>
    public void ShowSettings()
    {
        if (_settingsOpen) return;
        _settingsOpen = true;
        SettingsPanel.Load(_settings());
        var animate = !_settings().ReduceMotion;
        SettingsPanel.Transitions = null;
        SettingsPanel.RenderTransform = animate ? Avalonia.Media.Transformation.TransformOperations.Parse($"translateY({Math.Max(Bounds.Height, 600):0}px)") : null;
        SettingsPanel.Opacity = animate ? 1 : 0;
        SettingsPanel.IsVisible = true;
        Dispatcher.UIThread.Post(() =>
        {
            SettingsPanel.Transitions = SlideTransitions(animate);
            SettingsPanel.RenderTransform = animate ? Avalonia.Media.Transformation.TransformOperations.Parse("translateY(0px)") : null;
            SettingsPanel.Opacity = 1;
        }, DispatcherPriority.Background);
    }

    public async void HideSettings()
    {
        if (!_settingsOpen) return;
        _settingsOpen = false;
        var animate = !_settings().ReduceMotion;
        SettingsPanel.Transitions = SlideTransitions(animate);
        if (animate) SettingsPanel.RenderTransform = Avalonia.Media.Transformation.TransformOperations.Parse($"translateY({Math.Max(Bounds.Height, 600):0}px)");
        else SettingsPanel.Opacity = 0;
        await Task.Delay(animate ? 360 : 200);
        if (!_settingsOpen) SettingsPanel.IsVisible = false;
    }

    private static Transitions SlideTransitions(bool animate) => animate
        ? new Transitions
        {
            new Avalonia.Animation.TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(340), Easing = new Avalonia.Animation.Easings.CubicEaseOut() },
        }
        : new Transitions { new DoubleTransition { Property = Visual.OpacityProperty, Duration = TimeSpan.FromMilliseconds(150) } };

    public void RefreshChart() => _chart.Refresh();

    private void OnVmChanged()
    {
        foreach (var cls in new[] { "good", "warn", "bad", "charging", "offline" })
        {
            Ring.Classes.Set(cls, _vm.StateClass == cls);
            StatusDot.Classes.Set(cls, _vm.StateClass == cls);
        }
        Ring.ColorByValue = _vm.StateClass is "good" or "warn" or "bad";
        UpdatePercent();
    }

    private void UpdatePercent()
        => PercentText.Text = _vm.SocText.EndsWith('%') ? $"{Math.Round(Ring.Value):0}%" : _vm.SocText;

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!AllowClose)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }

    // ---- onboarding -------------------------------------------------------------------------------------------

    public async Task RunDiscoveryAsync()
    {
        _vm.ShowOnboarding = true;
        _discovery?.Cancel();
        _discovery = new CancellationTokenSource();
        var ct = _discovery.Token;
        OnboardingProgress.IsVisible = true;
        FoundList.IsVisible = false;
        ManualPanel.IsVisible = false;
        OnboardingStatus.Text = Loc.Instance["onboarding.searching"];
        IReadOnlyList<StationInfo> found = [];
        try { found = await MonitorHost.DiscoverAsync(_settings().StationPort, ct); }
        catch (LocalPortInUseException) { OnboardingStatus.Text = Loc.Instance["warn.portInUse"]; }
        catch (OperationCanceledException) { return; }
        catch (Exception) { }

        OnboardingProgress.IsVisible = false;
        ManualPanel.IsVisible = true;
        if (found.Count > 0)
        {
            OnboardingStatus.Text = Loc.Instance["onboarding.found"];
            FoundList.ItemsSource = found.Select(f => $"{f.Device}  \u00b7  {f.Address}").ToList();
            FoundList.Tag = found;
            FoundList.IsVisible = true;
            FoundList.SelectedIndex = 0;
        }
        else if (OnboardingStatus.Text == Loc.Instance["onboarding.searching"])
        {
            OnboardingStatus.Text = Loc.Instance["onboarding.notFound"];
        }
    }

    private void ConnectFromOnboarding()
    {
        string? address = null;
        if (FoundList.SelectedIndex >= 0 && FoundList.Tag is IReadOnlyList<StationInfo> found) address = found[FoundList.SelectedIndex].Address;
        else if (IPAddress.TryParse(ManualIp.Text?.Trim(), out var ip)) address = ip.ToString();

        if (address is null)
        {
            ManualError.Text = Loc.Instance["onboarding.invalidIp"];
            ManualError.IsVisible = true;
            return;
        }
        ManualError.IsVisible = false;
        var s = _settings();
        s.StationAddress = address;
        _saveSettings(s);
        _vm.ShowOnboarding = false;
        _host.Apply(s);
    }

    public void ShowAndActivate()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }
}
