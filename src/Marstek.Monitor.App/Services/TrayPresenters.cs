using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Marstek.Monitor.App.Localization;
using Marstek.Monitor.App.Platform;
using Marstek.Monitor.App.Settings;
using Marstek.Monitor.App.ViewModels;
using Marstek.Monitor.App.Views;

namespace Marstek.Monitor.App.Services;

/// <summary>The always-visible part: menu bar item on macOS, tray icon on Windows. All calls on the UI thread.</summary>
public interface ITrayPresenter : IDisposable
{
    event Action? OpenMain;
    event Action? OpenSettings;
    event Action? Quit;
    void Update(MainViewModel vm);
    void RefreshLabels();
    void ApplySettings(Marstek.Monitor.App.Settings.AppSettings settings) { }
}

public static class TrayPresenterFactory
{
    public static ITrayPresenter? Create(Application app, MainViewModel vm)
    {
        if (OperatingSystem.IsMacOS()) return new MacTrayPresenter();
        if (OperatingSystem.IsWindows()) return new WindowsTrayPresenter(app, vm);
        return null;
    }
}

public sealed class MacTrayPresenter : ITrayPresenter
{
    private const int StateTag = 1, PowerTag = 2, RemainingTag = 3, OpenTag = 10, SettingsTag = 12, QuitTag = 99;
    private readonly MacStatusItem _item;

    public event Action? OpenMain;
    public event Action? OpenSettings;
    public event Action? Quit;

    public MacTrayPresenter()
    {
        var l = Loc.Instance;
        _item = new MacStatusItem(new[]
        {
            new MacMenuEntry(StateTag, "", false),
            new MacMenuEntry(PowerTag, "", false),
            new MacMenuEntry(RemainingTag, "", false),
            new MacMenuEntry(0, "", false, true),
            new MacMenuEntry(OpenTag, l["menu.open"], true),
            new MacMenuEntry(SettingsTag, l["menu.settings"], true),
            new MacMenuEntry(0, "", false, true),
            new MacMenuEntry(QuitTag, l["menu.quit"], true),
        }, OnMenu);
        _item.PrimaryClick += () => OpenMain?.Invoke();
    }

    private void OnMenu(int tag)
    {
        switch (tag)
        {
            case OpenTag: OpenMain?.Invoke(); break;
            case SettingsTag: OpenSettings?.Invoke(); break;
            case QuitTag: Quit?.Invoke(); break;
        }
    }

    public void Update(MainViewModel vm)
    {
        _item.SetSymbol(vm.BatterySymbol, Loc.Instance["app.name"]);
        _item.SetTitle(vm.MenuBarText);
        _item.SetToolTip($"{Loc.Instance["app.name"]}: {vm.AccessibleSummary}");
        _item.SetItemTitle(StateTag, $"{vm.SocText}  \u00b7  {vm.StateText}");
        _item.SetItemTitle(PowerTag, $"{vm.PowerCaption}: {vm.PowerText}");
        _item.SetItemTitle(RemainingTag, $"{vm.RemainingCaption}: {vm.RemainingText}");
    }

    public void RefreshLabels()
    {
        var l = Loc.Instance;
        _item.SetItemTitle(OpenTag, l["menu.open"]);
        _item.SetItemTitle(SettingsTag, l["menu.settings"]);
        _item.SetItemTitle(QuitTag, l["menu.quit"]);
    }

    public void Dispose() => _item.Dispose();
}

/// <summary>
/// Windows tray icon: a small square badge with the percent number, details in the tooltip.
/// Not verified on Windows yet (Phase 7). Avalonia's TrayIcon reports clicks on Windows, so a click opens the main window.
/// </summary>
public sealed class WindowsTrayPresenter : ITrayPresenter
{
    private readonly TrayIcon _icon;
    private readonly TaskbarStripWindow _strip;
    private readonly NativeMenuItem _open = new(), _settings = new(), _quit = new();

    public event Action? OpenMain;
    public event Action? OpenSettings;
    public event Action? Quit;

    public WindowsTrayPresenter(Application app, MainViewModel vm)
    {
        _strip = new TaskbarStripWindow(vm);
        _strip.OpenMain += () => OpenMain?.Invoke();
        _strip.OpenSettings += () => OpenSettings?.Invoke();
        _strip.Quit += () => Quit?.Invoke();
        _open.Click += (_, _) => OpenMain?.Invoke();
        _settings.Click += (_, _) => OpenSettings?.Invoke();
        _quit.Click += (_, _) => Quit?.Invoke();
        _icon = new TrayIcon { Menu = new NativeMenu { _open, _settings, new NativeMenuItemSeparator(), _quit }, IsVisible = true };
        _icon.Clicked += (_, _) => OpenMain?.Invoke();
        TrayIcon.SetIcons(app, new TrayIcons { _icon });
        RefreshLabels();
    }

    public void ApplySettings(AppSettings settings) => _strip.SetShown(settings.ShowTaskbarStrip);

    public void Update(MainViewModel vm)
    {
        _strip.Refresh();
        var color = vm.StateClass switch
        {
            "good" => Color.Parse("#2FA36B"),
            "warn" => Color.Parse("#C98A00"),
            "bad" => Color.Parse("#D64545"),
            "charging" => Color.Parse("#2F7FD6"),
            _ => Color.Parse("#7A8493"),
        };
        var text = vm.SocText.TrimEnd('%');
        _icon.Icon = TrayIconRenderer.Render(text, color, Colors.White);
        _icon.ToolTipText = $"{Loc.Instance["app.name"]}\n{vm.SocText} \u00b7 {vm.StateText}\n{vm.PowerCaption}: {vm.PowerText}\n{vm.RemainingCaption}: {vm.RemainingText}";
    }

    public void RefreshLabels()
    {
        var l = Loc.Instance;
        _open.Header = l["menu.open"];
        _settings.Header = l["menu.settings"];
        _quit.Header = l["menu.quit"];
    }

    public void Dispose() { _strip.Shutdown(); _icon.Dispose(); }
}
