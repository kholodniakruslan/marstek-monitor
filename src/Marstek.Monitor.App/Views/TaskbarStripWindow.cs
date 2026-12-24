using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Marstek.Monitor.App.Localization;
using Marstek.Monitor.App.Platform;
using Marstek.Monitor.App.ViewModels;

namespace Marstek.Monitor.App.Views;

/// <summary>
/// Windows only: a small borderless window laid over the taskbar, just left of the notification area (the chevron).
/// Fixed columns (battery, percent, charge, discharge) are pinned to the notification area and never move;
/// the time text sits left of them, right-aligned, so only its left edge changes. Not verified on Windows yet.
/// </summary>
public sealed class TaskbarStripWindow : Window
{
    private const double TimeW = 200, BatW = 30, PctW = 40, UpW = 72, DownW = 70, H = 40, GapToTray = 6;
    private static readonly double TotalW = TimeW + 8 + BatW + PctW + UpW + DownW;

    private readonly MainViewModel _vm;
    private readonly TextBlock _time = Text(HorizontalAlignment.Right), _pct = Text(), _up = Text(), _down = Text(), _noLink = Text();
    private readonly Border _batFill = new() { CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left, Height = 8, Margin = new Thickness(2) };
    private readonly Border _batBody = new() { Width = 25, Height = 12, BorderThickness = new Thickness(1.3), CornerRadius = new CornerRadius(3) };
    private readonly Rectangle _batTip = new() { Width = 2, Height = 5, RadiusX = 1, RadiusY = 1 };
    private readonly TextBlock _cross = new() { Text = "\u2715", FontSize = 9, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private bool _dark = true, _enabled;
    private int _ticks;

    public event Action? OpenMain, OpenSettings, Quit;

    public TaskbarStripWindow(MainViewModel vm)
    {
        _vm = vm;
        WindowDecorations = WindowDecorations.None;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        CanResize = false;
        Focusable = false;
        Width = TotalW;
        Height = H;
        Background = Brushes.Transparent;
        WindowStartupLocation = WindowStartupLocation.Manual;   // Reposition() sets the position before the first Show()
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };

        var battery = new Panel { Width = BatW, Height = H, HorizontalAlignment = HorizontalAlignment.Left };
        var glyph = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Spacing = 0, Margin = new Thickness(0, 0, 0, 0) };
        var bodyHost = new Panel { Width = 25, Height = 12 };
        bodyHost.Children.Add(_batBody);
        bodyHost.Children.Add(_batFill);
        bodyHost.Children.Add(_cross);
        glyph.Children.Add(bodyHost);
        glyph.Children.Add(_batTip);
        battery.Children.Add(glyph);

        var grid = new Grid { Width = TotalW, Height = H };
        grid.ColumnDefinitions = new ColumnDefinitions($"{TimeW},8,{BatW},{PctW},{UpW},{DownW}");
        Place(grid, _time, 0); Place(grid, battery, 2); Place(grid, _pct, 3); Place(grid, _up, 4); Place(grid, _down, 5);
        Grid.SetColumn(_noLink, 3); Grid.SetColumnSpan(_noLink, 3); grid.Children.Add(_noLink);

        // an almost invisible fill so that the whole strip takes mouse clicks
        Content = new Border { Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), Child = grid };

        var menu = new ContextMenu();
        var open = new MenuItem(); var settings = new MenuItem(); var quit = new MenuItem();
        open.Click += (_, _) => OpenMain?.Invoke();
        settings.Click += (_, _) => OpenSettings?.Invoke();
        quit.Click += (_, _) => Quit?.Invoke();
        menu.Items.Add(open); menu.Items.Add(settings); menu.Items.Add(new Separator()); menu.Items.Add(quit);
        ContextMenu = menu;
        menu.Opening += (_, _) =>
        {
            open.Header = Loc.Instance["menu.open"]; settings.Header = Loc.Instance["menu.settings"]; quit.Header = Loc.Instance["menu.quit"];
        };
        PointerPressed += (_, e) => { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) OpenMain?.Invoke(); };

        Opened += (_, _) =>
        {
            if (TryGetPlatformHandle() is { } h) WindowsTaskbar.MakeToolWindow(h.Handle);
            Reposition();
        };
        _timer.Tick += (_, _) => Reposition();
        Refresh();
    }

    private static TextBlock Text(HorizontalAlignment align = HorizontalAlignment.Left) => new()
    {
        FontSize = 13, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = align,
        TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis,
    };

    private static void Place(Grid g, Control c, int column) { Grid.SetColumn(c, column); g.Children.Add(c); }

    /// <summary>Stops the timer and closes the window for good (app exit); a later tick must not show a closed window.</summary>
    public void Shutdown()
    {
        _enabled = false;
        _timer.Stop();
        Close();
    }

    public void SetShown(bool enabled)
    {
        _enabled = enabled;
        if (enabled) { _timer.Start(); Reposition(); }
        else { _timer.Stop(); if (IsVisible) Hide(); }
    }

    /// <summary>Applies the view model: texts, colours for the taskbar theme, battery glyph.</summary>
    public void Refresh()
    {
        _dark = WindowsTaskbar.TaskbarIsDark();
        var ink = _dark ? Colors.White : Color.Parse("#1A1A1A");
        var faint = Color.FromArgb(_dark ? (byte)110 : (byte)95, ink.R, ink.G, ink.B);
        var green = Color.Parse(_dark ? "#3ECF8E" : "#16874E");
        var orange = Color.Parse(_dark ? "#FF9A5C" : "#C2570C");
        var red = Color.Parse(_dark ? "#FF6B6B" : "#C62828");

        var offline = _vm.StripOffline;
        _pct.IsVisible = _up.IsVisible = _down.IsVisible = !offline;
        _noLink.IsVisible = offline;
        _noLink.Text = _vm.StripNoLink;
        _noLink.Foreground = new SolidColorBrush(red);

        _pct.Text = _vm.StripPercent; _pct.Foreground = new SolidColorBrush(ink);
        _up.Text = _vm.StripUp; _up.Foreground = new SolidColorBrush(_vm.StripUpActive ? green : faint);
        _down.Text = _vm.StripDown; _down.Foreground = new SolidColorBrush(_vm.StripDownActive ? orange : faint);
        _time.Text = _vm.StripTime; _time.Foreground = new SolidColorBrush(offline ? faint : ink);

        _batBody.BorderBrush = new SolidColorBrush(offline ? faint : ink);
        _batTip.Fill = new SolidColorBrush(offline ? faint : ink);
        _batFill.IsVisible = !offline;
        _batFill.Width = Math.Max(0, 21 * _vm.StripLevel);
        _batFill.Background = new SolidColorBrush(_vm.StripLevel < 0.2 ? orange : green);
        _cross.IsVisible = offline;
        _cross.Foreground = new SolidColorBrush(red);
    }

    /// <summary>
    /// Sticks the strip to the left edge of the notification area, vertically centred on the taskbar. The window is hidden
    /// for real (not made transparent, which would still take clicks) when there is no room or no taskbar to sit on.
    /// </summary>
    private void Reposition()
    {
        if (!_enabled) return;
        var place = Place();
        if (place is not { } at) { if (IsVisible) Hide(); return; }
        if (Position.X != at.X || Position.Y != at.Y) Position = at;
        if (!IsVisible) Show();
        if (++_ticks % 4 == 0 && TryGetPlatformHandle() is { } h) WindowsTaskbar.KeepOnTop(h.Handle);   // every 2 s: the taskbar raises itself when clicked
        if (WindowsTaskbar.TaskbarIsDark() != _dark) Refresh();   // the user switched Windows between light and dark
    }

    /// <summary>Where the strip goes in physical pixels, or null: no taskbar, not at the bottom, auto-hidden, or a full-screen app.</summary>
    private PixelPoint? Place()
    {
        if (WindowsTaskbar.Find() is not { } f || WindowsTaskbar.FullScreenAppRunning()) return null;
        var screen = Screens.Primary?.Bounds;
        if (screen is not { } sc) return null;
        var bar = f.Taskbar;
        // bottom taskbar only: a taskbar on a side or on top has no room for the strip; an auto-hidden one sits below the screen edge
        if (bar.Width < bar.Height || bar.Top < sc.Y + sc.Height / 2 || bar.Top >= sc.Bottom - 4) return null;
        var scale = RenderScaling;
        // the notification area must be a real rectangle inside the taskbar, otherwise fall back to a fixed guess
        var right = f.Notify is { } n && n.Width > 0 && n.Height > 0 && n.Left > bar.Left && n.Left < bar.Right
            ? n.Left : bar.Right - (int)(240 * scale);
        var x = right - (int)Math.Round((TotalW + GapToTray) * scale);
        var height = Math.Min(H, bar.Height / scale);          // a slim taskbar (small buttons) is lower than the strip
        if (Math.Abs(Height - height) > 0.5) Height = height;
        var y = bar.Top + (bar.Height - (int)Math.Round(height * scale)) / 2;
        return x < bar.Left ? null : new PixelPoint(x, y);
    }
}
