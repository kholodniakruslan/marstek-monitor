namespace Marstek.Monitor.App.Settings;

public static class AppPaths
{
    public static string DataDir
    {
        get
        {
            // .NET maps LocalApplicationData on macOS to ~/.local/share, so use ApplicationData there (~/Library/Application Support)
            var root = Environment.GetFolderPath(OperatingSystem.IsWindows()
                ? Environment.SpecialFolder.LocalApplicationData
                : Environment.SpecialFolder.ApplicationData);
            var dir = Environment.GetEnvironmentVariable("MARSTEK_MONITOR_DATA") is { Length: > 0 } custom
                ? custom   // for tests and screenshots with a separate profile
                // Windows: the installer owns %LOCALAPPDATA%\Programs\Marstek Monitor and replaces it on update, so data lives in its own folder
                : Path.Combine(root, OperatingSystem.IsWindows() ? "MarstekMonitorData" : "MarstekMonitor");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static string DatabasePath => Path.Combine(DataDir, "history.db");
    public static string SettingsPath => Path.Combine(DataDir, "settings.json");
    public static string LockPath => Path.Combine(DataDir, "instance.lock");
}
