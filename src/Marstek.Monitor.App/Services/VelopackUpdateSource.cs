using System.Runtime.InteropServices;
using Velopack;
using Velopack.Sources;

namespace Marstek.Monitor.App.Services;

/// <summary>Updates from the GitHub Releases of the project, one Velopack channel per OS and CPU architecture.</summary>
public sealed class VelopackUpdateSource : Marstek.Monitor.App.Services.IUpdateSource
{
    public const string RepositoryUrl = "https://github.com/kholodniakruslan/marstek-monitor";

    private readonly UpdateManager _manager;
    private UpdateInfo? _info;

    public VelopackUpdateSource()
    {
        var options = new UpdateOptions { ExplicitChannel = Channel() };
        // MARSTEK_UPDATE_URL points the updater at another web folder: used to test updates without publishing a release
        var testUrl = Environment.GetEnvironmentVariable("MARSTEK_UPDATE_URL");
        Velopack.Sources.IUpdateSource source = string.IsNullOrWhiteSpace(testUrl) ? new GithubSource(RepositoryUrl, null, false) : new SimpleWebSource(testUrl);
        _manager = new UpdateManager(source, options);
    }

    /// <summary>"win", "osx-x64" or "osx-arm64": must match the channel used by the release workflow.</summary>
    public static string Channel()
        => OperatingSystem.IsWindows() ? "win"
         : OperatingSystem.IsMacOS() ? (RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "osx-arm64" : "osx-x64")
         : "linux";

    public bool IsInstalled => _manager.IsInstalled;

    public async Task<string?> CheckAsync(CancellationToken ct)
    {
        _info = await _manager.CheckForUpdatesAsync();
        return _info?.TargetFullRelease.Version.ToString();
    }

    public Task DownloadAsync(CancellationToken ct)
        => _info is null ? Task.CompletedTask : _manager.DownloadUpdatesAsync(_info, cancelToken: ct);

    public void ApplyAndRestart()
    {
        if (_info is not null) _manager.ApplyUpdatesAndRestart(_info.TargetFullRelease);
    }
}
