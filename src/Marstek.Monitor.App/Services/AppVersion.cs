using System.Reflection;

namespace Marstek.Monitor.App.Services;

public static class AppVersion
{
    /// <summary>Version from the build ("1.2.3", or "0.0.0-dev" for a local build), without the git hash suffix.</summary>
    public static string Current { get; } = Read();

    private static string Read()
    {
        var v = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0-dev";
        var plus = v.IndexOf('+');
        return plus >= 0 ? v[..plus] : v;
    }
}
