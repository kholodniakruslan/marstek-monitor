using System.Runtime.InteropServices;

namespace Marstek.Monitor.App.Platform;

/// <summary>Win32 calls to find the taskbar and its notification area, and to keep a window on top of it.</summary>
internal static class WindowsTaskbar
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect { public int Left, Top, Right, Bottom; public int Width => Right - Left; public int Height => Bottom - Top; }

    [DllImport("user32", CharSet = CharSet.Unicode, EntryPoint = "FindWindowW")]
    private static extern IntPtr FindWindow(string className, string? windowName);

    [DllImport("user32", CharSet = CharSet.Unicode, EntryPoint = "FindWindowExW")]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? windowName);

    [DllImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);

    [DllImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    [DllImport("shell32")]
    private static extern int SHQueryUserNotificationState(out int state);

    /// <summary>
    /// True while a full-screen app, a full-screen game or a presentation owns the screen (the taskbar is hidden then,
    /// and a topmost strip would stay on top of the video).
    /// </summary>
    public static bool FullScreenAppRunning()
    {
        try { return SHQueryUserNotificationState(out var state) == 0 && state is 2 or 3 or 4; }   // BUSY, D3D full screen, presentation mode
        catch (Exception) { return false; }
    }

    private const int GwlExStyle = -20;
    private const long WsExToolWindow = 0x80, WsExNoActivate = 0x08000000;
    private const uint SwpNoSize = 0x1, SwpNoMove = 0x2, SwpNoActivate = 0x10;
    private static readonly IntPtr HwndTopmost = new(-1);

    /// <summary>Taskbar rectangle and the notification area (clock, chevron, icons) in physical pixels; null when there is no taskbar.</summary>
    public static (Rect Taskbar, Rect? Notify)? Find()
    {
        var bar = FindWindow("Shell_TrayWnd", null);
        if (bar == IntPtr.Zero || !GetWindowRect(bar, out var barRect)) return null;
        var notify = FindWindowEx(bar, IntPtr.Zero, "TrayNotifyWnd", null);
        Rect? notifyRect = notify != IntPtr.Zero && GetWindowRect(notify, out var n) ? n : null;
        return (barRect, notifyRect);
    }

    /// <summary>The strip must not take focus or show in Alt+Tab.</summary>
    public static void MakeToolWindow(IntPtr hwnd)
    {
        var style = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
        SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr(style | WsExToolWindow | WsExNoActivate));
    }

    /// <summary>Puts the window back above the taskbar (the taskbar raises itself when it is clicked).</summary>
    public static void KeepOnTop(IntPtr hwnd)
        => SetWindowPos(hwnd, HwndTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);

    /// <summary>True when the taskbar is drawn dark (Windows setting "Choose your default Windows mode").</summary>
    public static bool TaskbarIsDark()
    {
        if (!OperatingSystem.IsWindows()) return true;
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("SystemUsesLightTheme") is not int light || light == 0;
        }
        catch (Exception) { return true; }
    }
}
