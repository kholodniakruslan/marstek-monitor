using System.Diagnostics;

namespace Marstek.Monitor.App.Services;

/// <summary>Launch at login. macOS: a LaunchAgent plist. Windows: the HKCU Run key (Windows not yet verified).</summary>
public static class Autostart
{
    private const string Label = "local.marstek.monitor";
    /// <summary>Tests point this at a temporary folder so the real LaunchAgents folder is never touched.</summary>
    internal static string? PlistDirectoryOverride { get; set; }

    private static string PlistPath => Path.Combine(
        PlistDirectoryOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "LaunchAgents"),
        Label + ".plist");

    public static bool IsEnabled()
    {
        if (OperatingSystem.IsMacOS()) return File.Exists(PlistPath);
        if (OperatingSystem.IsWindows()) return WindowsValue() is not null;
        return false;
    }

    public static void Set(bool enabled, string? executable = null)
    {
        var exe = executable ?? Environment.ProcessPath;
        if (exe is null) return;
        if (OperatingSystem.IsMacOS())
        {
            if (!enabled) { if (File.Exists(PlistPath)) File.Delete(PlistPath); return; }
            Directory.CreateDirectory(Path.GetDirectoryName(PlistPath)!);
            var xml = $"""
                <?xml version="1.0" encoding="UTF-8"?>
                <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
                <plist version="1.0"><dict>
                <key>Label</key><string>{Label}</string>
                <key>ProgramArguments</key><array><string>{System.Security.SecurityElement.Escape(exe)}</string></array>
                <key>RunAtLoad</key><true/>
                </dict></plist>
                """;
            File.WriteAllText(PlistPath, xml);
        }
        else if (OperatingSystem.IsWindows())
        {
            SetWindows(enabled, exe);
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static string? WindowsValue()
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        return key?.GetValue("MarstekMonitor") as string;
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void SetWindows(bool enabled, string exe)
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if (enabled) key.SetValue("MarstekMonitor", $"\"{exe}\"");
        else key.DeleteValue("MarstekMonitor", throwOnMissingValue: false);
    }
}
