using Marstek.Monitor.App.Services;
using Marstek.Monitor.App.Settings;

namespace Marstek.Monitor.Tests;

public class UpdateServiceTests
{
    private sealed class FakeSource(bool installed = true, string? newer = null, bool throws = false) : IUpdateSource
    {
        public int Checks, Downloads, Applies;
        public bool IsInstalled => installed;
        public Task<string?> CheckAsync(CancellationToken ct) { Checks++; if (throws) throw new HttpRequestException("offline"); return Task.FromResult(newer); }
        public Task DownloadAsync(CancellationToken ct) { Downloads++; return Task.CompletedTask; }
        public void ApplyAndRestart() => Applies++;
    }

    private static UpdateService Make(FakeSource src, bool auto = true, bool hidden = true) => new(src, "0.1.0", () => auto, () => hidden);

    [Fact]
    public async Task No_newer_release_is_up_to_date()
    {
        var src = new FakeSource();
        var svc = Make(src);
        await svc.CheckAsync(manual: true);
        Assert.Equal(UpdateState.UpToDate, svc.State);
        Assert.Equal(0, src.Downloads);
    }

    [Fact]
    public async Task Newer_release_is_downloaded_and_applied_when_window_is_hidden()
    {
        var src = new FakeSource(newer: "0.1.1");
        var svc = Make(src, auto: true, hidden: true);
        await svc.CheckAsync(manual: false);
        Assert.Equal(1, src.Downloads);
        Assert.Equal("0.1.1", svc.AvailableVersion);
        Assert.Equal(1, src.Applies);
    }

    [Fact]
    public async Task Visible_window_waits_for_the_user()
    {
        var src = new FakeSource(newer: "0.1.1");
        var svc = Make(src, hidden: false);
        await svc.CheckAsync(manual: false);
        Assert.Equal(UpdateState.Ready, svc.State);
        Assert.Equal(0, src.Applies);
        svc.ApplyNow();
        Assert.Equal(1, src.Applies);
    }

    [Fact]
    public async Task Manual_check_with_auto_update_off_downloads_but_does_not_install_by_itself()
    {
        var src = new FakeSource(newer: "0.1.1");
        var svc = Make(src, auto: false, hidden: true);
        await svc.CheckAsync(manual: true);
        Assert.Equal(UpdateState.Ready, svc.State);
        Assert.Equal(0, src.Applies);
    }

    [Fact]
    public async Task Scheduler_makes_no_request_when_auto_update_is_off()
    {
        var src = new FakeSource(newer: "0.1.1");
        using var svc = Make(src, auto: false);
        svc.StartSchedule(TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(20));
        await Task.Delay(200);
        Assert.Equal(0, src.Checks);
    }

    [Fact]
    public async Task Failed_check_keeps_the_app_alive_and_reports_failure()
    {
        var svc = Make(new FakeSource(throws: true));
        await svc.CheckAsync(manual: true);
        Assert.Equal(UpdateState.Failed, svc.State);
        Assert.False(string.IsNullOrEmpty(svc.Error));
    }

    [Fact]
    public async Task Not_installed_means_disabled_and_no_request()
    {
        var src = new FakeSource(installed: false, newer: "9.9.9");
        var svc = Make(src);
        await svc.CheckAsync(manual: true);
        Assert.Equal(UpdateState.Disabled, svc.State);
        Assert.Equal(0, src.Checks);
    }

    [Fact]
    public void Auto_update_defaults_to_true_and_missing_key_means_true()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        var path = Path.Combine(dir, "settings.json");
        File.WriteAllText(path, "{ \"Theme\": \"dark\" }");
        Assert.True(new SettingsStore(path).Load().AutoUpdate);

        var store = new SettingsStore(path);
        var s = store.Load();
        s.AutoUpdate = false;
        store.Save(s);
        Assert.False(new SettingsStore(path).Load().AutoUpdate);
    }
}
