using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Marstek.Monitor.App.Localization;
using Marstek.Monitor.App.Services;
using Marstek.Monitor.App.Settings;
using Marstek.Monitor.App.ViewModels;
using Marstek.Monitor.App.Views;
using Marstek.Monitor.Storage;

namespace Marstek.Monitor.App;

public partial class App : Application
{
    private IClassicDesktopStyleApplicationLifetime? _desktop;
    private SingleInstance? _single;
    private SettingsStore? _settingsStore;
    private AppSettings _settings = new();
    private SampleStore? _store;
    private MonitorHost? _host;
    private MainViewModel? _vm;
    private MainWindow? _main;
    private ITrayPresenter? _tray;
    private UpdateService? _updates;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _desktop = desktop;
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            _single = new SingleInstance();
            if (!_single.TryAcquire())
            {
                desktop.Shutdown();
                base.OnFrameworkInitializationCompleted();
                return;
            }
            _single.ShowRequested += () => Dispatcher.UIThread.Post(ShowMain);

            _settingsStore = new SettingsStore(AppPaths.SettingsPath);
            _settings = _settingsStore.Load();
            Loc.Instance.SetLanguage(_settings.Language);
            ApplyTheme();

            _store = OpenStore();
            _host = new MonitorHost(_settings, _store, new SystemNotifier());
            _host.AddressChanged += address => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                _settings.StationAddress = address;
                SaveSettings(_settings);
            });
            _vm = new MainViewModel { LowThreshold = _settings.LowChargeThresholdPercent };

            LocalNetworkPrompt.Trigger(TimeSpan.FromSeconds(30));   // macOS: makes the system ask for local network access

            _main = new MainWindow(_vm, _host, () => _settings, SaveSettings);
            _main.OpenSettingsRequested += OpenSettings;
            _updates = new UpdateService(new GithubUpdateSource(GithubUpdateSource.CreateClient(), AppVersion.Current, Path.Combine(AppPaths.DataDir, "updates")), AppVersion.Current, () => _settings.AutoUpdate, () => Dispatcher.UIThread.Invoke(() => !_main.IsVisible));   // called from the update thread, the window may only be read on the UI thread
            _main.AttachUpdates(_updates);
            _updates.StartSchedule(TimeSpan.FromSeconds(60), TimeSpan.FromHours(6));
            desktop.MainWindow = _main;

            _tray = TrayPresenterFactory.Create(this, _vm);
            if (_tray is not null)
            {
                _tray.OpenMain += ShowMain;
                _tray.OpenSettings += OpenSettings;
                _tray.Quit += Quit;
                Loc.Instance.PropertyChanged += (_, e) => { if (e.PropertyName == "Item[]") Dispatcher.UIThread.Post(() => { _tray.RefreshLabels(); _tray.Update(_vm); }); };
                _tray.Update(_vm);
                _tray.ApplySettings(_settings);
            }

            _host.Changed += live => Dispatcher.UIThread.Post(() =>
            {
                _vm.Apply(live);
                _tray?.Update(_vm);
            });
            _host.Start();

            // The window does not open at start: the menu bar item (macOS) or tray icon (Windows) is the app.
            // Only the first run, with no station chosen yet, shows the window for onboarding.
            var configured = !string.IsNullOrWhiteSpace(_settings.StationAddress);
            if (!(configured && _tray is not null)) _main.Show();
            if (OperatingSystem.IsMacOS()) Dispatcher.UIThread.Post(MenuBarOnlyPolicy);

            if (TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime activatable)
                activatable.Activated += (_, e) => { if (e.Kind == ActivationKind.Reopen) ShowMain(); };
            desktop.Exit += (_, _) => Cleanup();
        }
        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>macOS: no Dock icon and no app menu; the app lives in the menu bar (like LSUIElement in a packaged app).</summary>
    private static void MenuBarOnlyPolicy()
    {
        var app = Platform.ObjC.Send(Platform.ObjC.Cls("NSApplication"), Platform.ObjC.Sel("sharedApplication"));
        Platform.ObjC.Send(app, Platform.ObjC.Sel("setActivationPolicy:"), 1L); // NSApplicationActivationPolicyAccessory
    }

    private static SampleStore OpenStore()
    {
        try { return new SampleStore(AppPaths.DatabasePath); }
        catch (Exception)
        {
            // history unavailable (corrupt or locked file): keep monitoring with a throwaway database
            return new SampleStore(Path.Combine(Path.GetTempPath(), $"marstek-monitor-{Environment.UserName}.db"));
        }
    }

    private void ApplyTheme()
        => RequestedThemeVariant = _settings.Theme switch { "light" => ThemeVariant.Light, "dark" => ThemeVariant.Dark, _ => ThemeVariant.Default };

    private void SaveSettings(AppSettings s)
    {
        _settings = s;
        _settingsStore!.Save(s);
        try { Autostart.Set(s.LaunchAtLogin); } catch (Exception) { }
        Loc.Instance.SetLanguage(s.Language);
        ApplyTheme();
        _vm!.LowThreshold = s.LowChargeThresholdPercent;
        _main!.ApplyMotionSetting();
        _host!.Apply(s);
        _tray?.ApplySettings(s);
    }

    private void ShowMain()
    {
        _main?.ShowAndActivate();
    }

    private void OpenSettings()
    {
        ShowMain();
        _main?.ShowSettings();
    }

    private void Quit()
    {
        if (_main is not null) _main.AllowClose = true;
        _desktop?.Shutdown();
    }

    private void Cleanup()
    {
        _tray?.Dispose();
        _host?.Stop();
        _store?.Dispose();
        _single?.Dispose();
    }
}
