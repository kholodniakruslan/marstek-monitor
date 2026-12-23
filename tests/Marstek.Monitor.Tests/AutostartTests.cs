using Marstek.Monitor.App.Services;

namespace Marstek.Monitor.Tests;

public class AutostartTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "marstek-launchagents-" + Guid.NewGuid().ToString("N"));

    [Fact] // AC18
    public void Macos_launch_agent_is_created_and_removed()
    {
        if (!OperatingSystem.IsMacOS()) return;
        Autostart.PlistDirectoryOverride = _dir;
        try
        {
            Assert.False(Autostart.IsEnabled());
            Autostart.Set(true, "/Applications/Marstek Monitor.app/Contents/MacOS/MarstekMonitor");
            Assert.True(Autostart.IsEnabled());
            var xml = File.ReadAllText(Path.Combine(_dir, "local.marstek.monitor.plist"));
            Assert.Contains("RunAtLoad", xml);
            Assert.Contains("/Applications/Marstek Monitor.app/Contents/MacOS/MarstekMonitor", xml);
            Autostart.Set(false);
            Assert.False(Autostart.IsEnabled());
        }
        finally { Autostart.PlistDirectoryOverride = null; }
    }

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }
}
