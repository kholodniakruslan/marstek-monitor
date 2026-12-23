using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace Marstek.Monitor.App.Services;

/// <summary>What the latest GitHub release offers for this platform.</summary>
public sealed record ReleaseOffer(string Version, string AssetName, string AssetUrl, string SumsUrl);

/// <summary>Pure helpers of the updater: release JSON parsing, version comparison, checksum lookup. No I/O, so they are unit tested.</summary>
public static class ReleaseLogic
{
    public const string SumsName = "SHA256SUMS.txt";

    /// <summary>Update payload per platform: a zip of the .app on macOS, the installer on Windows.</summary>
    public static string AssetNameFor(bool windows) => windows ? "MarstekMonitor-win-Setup.exe" : "MarstekMonitor-osx-x64.zip";

    public static bool TryParseVersion(string? text, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim().TrimStart('v', 'V');
        var cut = t.IndexOfAny(['-', '+']);
        if (cut >= 0) t = t[..cut];
        return Version.TryParse(t, out var v) && (version = v) is not null;
    }

    /// <summary>The offer when the release is newer than <paramref name="current"/> and carries both the payload and the checksum file; otherwise null.</summary>
    public static ReleaseOffer? Parse(string releaseJson, string current, string assetName)
    {
        using var doc = JsonDocument.Parse(releaseJson);
        var root = doc.RootElement;
        if (root.TryGetProperty("draft", out var d) && d.GetBoolean()) return null;
        if (root.TryGetProperty("prerelease", out var p) && p.GetBoolean()) return null;
        var tag = root.GetProperty("tag_name").GetString();
        if (!TryParseVersion(tag, out var latest)) return null;
        if (!TryParseVersion(current, out var now)) now = new Version(0, 0, 0);
        if (latest <= now) return null;

        string? asset = null, sums = null;
        foreach (var a in root.GetProperty("assets").EnumerateArray())
        {
            var name = a.GetProperty("name").GetString();
            var url = a.GetProperty("browser_download_url").GetString();
            if (name == assetName) asset = url;
            else if (name == SumsName) sums = url;
        }
        return asset is null || sums is null ? null : new ReleaseOffer(latest.ToString(3), assetName, asset, sums);
    }

    /// <summary>Finds the SHA-256 of <paramref name="fileName"/> in a "sha256sum" style list ("hash  name").</summary>
    public static string? FindChecksum(string sums, string fileName)
    {
        foreach (var line in sums.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = line.Split([' ', '\t', '*'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && parts[^1] == fileName && parts[0].Length == 64) return parts[0].ToLowerInvariant();
        }
        return null;
    }
}

/// <summary>
/// Own updater: reads the latest GitHub release, downloads the platform payload, verifies its SHA-256 from the release's
/// SHA256SUMS.txt, and swaps the installation. macOS replaces the .app bundle with a small shell script after the app exits;
/// Windows runs the downloaded Inno Setup installer silently, which replaces the files and starts the app again.
/// </summary>
public sealed class GithubUpdateSource : IUpdateSource
{
    public const string Repository = "kholodniakruslan/marstek-monitor";

    private readonly HttpClient _http;
    private readonly string _current;
    private readonly string _apiUrl;
    private readonly string _downloadDir;
    private ReleaseOffer? _offer;
    private string? _payload;

    public GithubUpdateSource(HttpClient http, string currentVersion, string downloadDir)
    {
        _http = http;
        _current = currentVersion;
        _downloadDir = downloadDir;
        // MARSTEK_UPDATE_API points the updater at another endpoint with the same JSON: used to test updates without a release
        _apiUrl = Environment.GetEnvironmentVariable("MARSTEK_UPDATE_API") is { Length: > 0 } api
            ? api
            : $"https://api.github.com/repos/{Repository}/releases/latest";
        if (!_http.DefaultRequestHeaders.UserAgent.Any()) _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("MarstekMonitor", currentVersion));
    }

    public static HttpClient CreateClient() => new() { Timeout = TimeSpan.FromMinutes(5) };

    /// <summary>Only a copy that the installer put in place updates itself: a .app bundle on macOS, a folder with the uninstaller on Windows.</summary>
    public bool IsInstalled
        => OperatingSystem.IsMacOS() ? BundlePath() is not null
         : OperatingSystem.IsWindows() && File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));

    private static string? BundlePath()
    {
        var dir = AppContext.BaseDirectory.TrimEnd('/');
        var marker = ".app/Contents/MacOS";
        var i = dir.LastIndexOf(marker, StringComparison.Ordinal);
        return i < 0 ? null : dir[..(i + 4)];
    }

    public async Task<string?> CheckAsync(CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, _apiUrl);
        req.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var resp = await _http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        _offer = ReleaseLogic.Parse(await resp.Content.ReadAsStringAsync(ct), _current, ReleaseLogic.AssetNameFor(OperatingSystem.IsWindows()));
        return _offer?.Version;
    }

    public async Task DownloadAsync(CancellationToken ct)
    {
        var offer = _offer ?? throw new InvalidOperationException("No update was found.");
        Directory.CreateDirectory(_downloadDir);
        var sums = await _http.GetStringAsync(offer.SumsUrl, ct);
        var expected = ReleaseLogic.FindChecksum(sums, offer.AssetName) ?? throw new InvalidOperationException("The release has no checksum for the update file.");

        var target = Path.Combine(_downloadDir, offer.Version + "-" + offer.AssetName);
        var part = target + ".part";
        using (var resp = await _http.GetAsync(offer.AssetUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            resp.EnsureSuccessStatusCode();
            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(part);
            await src.CopyToAsync(dst, ct);
        }
        await using (var check = File.OpenRead(part))
        {
            var actual = Convert.ToHexString(await SHA256.HashDataAsync(check, ct)).ToLowerInvariant();
            if (actual != expected) { File.Delete(part); throw new InvalidOperationException("The downloaded update is damaged (checksum mismatch)."); }
        }
        File.Move(part, target, overwrite: true);
        _payload = target;
    }

    public void ApplyAndRestart()
    {
        if (_payload is null) return;
        if (OperatingSystem.IsWindows()) ApplyWindows(_payload);
        else if (OperatingSystem.IsMacOS()) ApplyMac(_payload);
        else return;
        Environment.Exit(0);
    }

    private static void ApplyWindows(string installer)
    {
        Process.Start(new ProcessStartInfo(installer, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS") { UseShellExecute = false });
    }

    private void ApplyMac(string zip)
    {
        var bundle = BundlePath() ?? throw new InvalidOperationException("The app is not running from an installed bundle.");
        var parent = Path.GetDirectoryName(bundle)!;
        var probe = Path.Combine(parent, ".marstek-write-test");
        try { File.WriteAllText(probe, ""); File.Delete(probe); }
        catch { throw new InvalidOperationException("No permission to replace the app in " + parent + "."); }

        var script = Path.Combine(_downloadDir, "apply-update.sh");
        File.WriteAllText(script, MacScript);
        var psi = new ProcessStartInfo("/bin/sh") { UseShellExecute = false };
        foreach (var a in new[] { script, Environment.ProcessId.ToString(), zip, bundle }) psi.ArgumentList.Add(a);
        Process.Start(psi);
    }

    // Waits for the app to exit, swaps the bundle (keeping the old one until the new one is in place), starts the new app.
    private const string MacScript = """
        #!/bin/sh
        PID="$1"; ZIP="$2"; APP="$3"
        while kill -0 "$PID" 2>/dev/null; do sleep 0.5; done
        TMP="$(mktemp -d)"
        if ditto -x -k "$ZIP" "$TMP" && [ -d "$TMP/Marstek Monitor.app" ]; then
          rm -rf "$APP.old"
          if mv "$APP" "$APP.old" && mv "$TMP/Marstek Monitor.app" "$APP"; then rm -rf "$APP.old"; else mv "$APP.old" "$APP" 2>/dev/null; fi
        fi
        rm -rf "$TMP"
        xattr -dr com.apple.quarantine "$APP" 2>/dev/null
        open "$APP"
        """;
}
